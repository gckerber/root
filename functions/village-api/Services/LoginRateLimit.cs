using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;

namespace SaintLouisvilleApi.Services;

public enum RateDecision
{
    Allowed,
    Blocked,
    Unavailable
}

// The limit is shared by every function instance. It is not keyed by X-Forwarded-For.
public static class LoginRatePolicy
{
    public const int UsernameMax = 10;
    public const int AddressMax = 30;
    public const int GlobalMax = 60;
    public const long WindowMs = 10 * 60 * 1000L;

    public static RateDecision Decide(int usernameCount, int? addressCount, int globalCount)
    {
        if (globalCount > GlobalMax || usernameCount > UsernameMax) return RateDecision.Blocked;
        if (addressCount.HasValue && addressCount.Value > AddressMax) return RateDecision.Blocked;
        return RateDecision.Allowed;
    }

    public static string UsernameBucket(string? username)
    {
        var normalized = (username ?? "").Trim().ToLowerInvariant();
        return "user:" + Sha256Hex(normalized);
    }

    public static string AddressBucket(string address) => "ip:" + Sha256Hex(address);

    public static string Sha256Hex(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

// App Service overwrites X-Client-IP and Client-IP. X-Forwarded-For is appended to,
// so the first address is chosen by the caller and cannot be used for a limit.
public static class ClientAddress
{
    public static string? FromPlatformHeaders(string? xClientIp, string? clientIp) =>
        Single(xClientIp) ?? Single(clientIp);

    public static string? Single(string? header)
    {
        if (string.IsNullOrWhiteSpace(header) || header.Contains(',')) return null;
        return Normalize(header);
    }

    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var token = raw.Trim();
        if (token.StartsWith('[') && token.Contains(']'))
        {
            var end = token.IndexOf(']');
            token = token[1..end];
        }
        else if (token.Count(static c => c == ':') == 1 && token.Contains('.'))
        {
            token = token[..token.LastIndexOf(':')];
        }
        if (!IPAddress.TryParse(token, out var ip)) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.ToString();
    }
}

public interface ILoginAttemptStore
{
    Task<int?> IncrementAsync(string id, long nowMs);
    Task ClearAsync(string id);
}

public sealed class MemoryLoginAttemptStore : ILoginAttemptStore
{
    private readonly ConcurrentDictionary<string, Attempt> _items = new();
    private readonly record struct Attempt(int Count, long Start);

    public Task<int?> IncrementAsync(string id, long nowMs)
    {
        var next = _items.AddOrUpdate(
            id,
            _ => new Attempt(1, nowMs),
            (_, cur) => nowMs - cur.Start > LoginRatePolicy.WindowMs
                ? new Attempt(1, nowMs)
                : new Attempt(cur.Count + 1, cur.Start));
        return Task.FromResult<int?>(next.Count);
    }

    public Task ClearAsync(string id)
    {
        _items.TryRemove(id, out _);
        return Task.CompletedTask;
    }
}

public sealed class CosmosLoginAttemptStore : ILoginAttemptStore
{
    private readonly Container _container;

    public CosmosLoginAttemptStore(Container container) => _container = container;

    public async Task<int?> IncrementAsync(string id, long nowMs)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            LoginAttemptDocument? doc = null;
            string? etag = null;
            try
            {
                var read = await _container.ReadItemAsync<LoginAttemptDocument>(id, new PartitionKey(id));
                doc = read.Resource;
                etag = read.ETag;
            }
            catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                doc = null;
            }
            catch (CosmosException)
            {
                return null;
            }

            var fresh = doc == null || nowMs - doc.start > LoginRatePolicy.WindowMs;
            var next = new LoginAttemptDocument
            {
                id = id,
                start = fresh ? nowMs : doc!.start,
                count = fresh ? 1 : doc!.count + 1,
                ttl = 1200
            };
            try
            {
                if (doc == null)
                    await _container.CreateItemAsync(next, new PartitionKey(id));
                else
                    await _container.ReplaceItemAsync(next, id, new PartitionKey(id), new ItemRequestOptions { IfMatchEtag = etag });
                return next.count;
            }
            catch (CosmosException ex) when (ex.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed)
            {
                continue;
            }
            catch (CosmosException)
            {
                return null;
            }
        }
        return null;
    }

    public async Task ClearAsync(string id)
    {
        try
        {
            await _container.DeleteItemAsync<LoginAttemptDocument>(id, new PartitionKey(id));
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
        }
    }
}

public sealed class LoginAttemptDocument
{
    public string id { get; set; } = "";
    public long start { get; set; }
    public int count { get; set; }
    public int ttl { get; set; } = 1200;
}

public sealed class LoginRateLimiter
{
    private readonly CosmosService? _cosmos;
    private readonly ILogger<LoginRateLimiter>? _logger;
    private readonly ILoginAttemptStore? _injected;
    private readonly MemoryLoginAttemptStore _memory = new();
    private readonly SemaphoreSlim _ready = new(1, 1);
    private ILoginAttemptStore? _shared;
    private bool _sharedFailed;

    public LoginRateLimiter(CosmosService cosmos, ILogger<LoginRateLimiter> logger)
    {
        _cosmos = cosmos;
        _logger = logger;
    }

    public LoginRateLimiter(ILoginAttemptStore store) => _injected = store;

    public async Task<RateDecision> RecordAsync(string? platformIp, string? username, long nowMs)
    {
        var store = await StoreAsync();
        if (store == null) return RateDecision.Unavailable;

        var global = await store.IncrementAsync("global", nowMs);
        var user = await store.IncrementAsync(LoginRatePolicy.UsernameBucket(username), nowMs);
        if (global == null || user == null) return RateDecision.Unavailable;

        int? address = null;
        if (!string.IsNullOrEmpty(platformIp))
        {
            address = await store.IncrementAsync(LoginRatePolicy.AddressBucket(platformIp), nowMs);
            if (address == null) return RateDecision.Unavailable;
        }
        return LoginRatePolicy.Decide(user.Value, address, global.Value);
    }

    public async Task ClearUsernameAsync(string? username)
    {
        try
        {
            var store = await StoreAsync();
            if (store == null) return;
            await store.ClearAsync(LoginRatePolicy.UsernameBucket(username));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not clear the sign-in attempt counter after a successful sign-in.");
        }
    }

    private async Task<ILoginAttemptStore?> StoreAsync()
    {
        if (_injected != null) return _injected;
        if (_cosmos == null || !_cosmos.IsAvailable) return _memory;
        if (_shared != null) return _shared;
        if (_sharedFailed) return null;

        await _ready.WaitAsync();
        try
        {
            if (_shared != null) return _shared;
            if (_sharedFailed) return null;
            var container = await _cosmos.EnsureLoginAttemptContainerAsync();
            _shared = new CosmosLoginAttemptStore(container);
            return _shared;
        }
        catch (Exception ex)
        {
            _sharedFailed = true;
            _logger?.LogError(ex, "Admin sign-in rate limit could not be stored. Sign-in is refused until Cosmos container adminLoginAttempts is available.");
            return null;
        }
        finally
        {
            _ready.Release();
        }
    }
}
