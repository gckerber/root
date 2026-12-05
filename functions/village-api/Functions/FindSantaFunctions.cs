// Functions/FindSantaFunctions.cs
// Anonymous counters for the Find Santa holiday game.
// POST /api/find-santa  { "event": "start" | "found" | "complete" }  — public, increments only
// GET  /api/find-santa  — admin (x-admin-key), daily totals and overall totals
// There is no update or delete: the counts cannot be reset through the API.
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using SaintLouisvilleApi.Models;
using SaintLouisvilleApi.Services;

namespace SaintLouisvilleApi.Functions;

public class FindSantaFunctions : FunctionBase
{
    private readonly CosmosService _cosmos;
    private const string Container = "settings";
    private const string Partition = "settings";
    private const int MaxBodyChars = 200;

    // Used only when Cosmos is not configured (local demo). Production writes to Cosmos.
    private static readonly FindSantaMemory Demo = new();
    private static readonly ConcurrentDictionary<string, FindSantaGate> Gates = new();
    // One cap shared by every caller. It bounds how fast the totals can be pushed up,
    // and how many per-address gates can exist, even if an address is faked.
    private static readonly FindSantaGate Global = new();
    private const int GlobalPerMinute = 600;
    private static readonly TimeSpan GateIdle = TimeSpan.FromMinutes(10);
    private static long _nextSweepTicks;
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public FindSantaFunctions(CosmosService cosmos, ILogger<FindSantaFunctions> logger)
        : base(logger) => _cosmos = cosmos;

    // One route for both verbs. Separate functions on the same path fail to start.
    [Function("FindSanta")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", "options", Route = "find-santa")] HttpRequestData req)
    {
        if (req.Method == "OPTIONS") return Cors(req);
        if (req.Method == "GET") return await Read(req);
        return await Record(req);
    }

    private async Task<HttpResponseData> Record(HttpRequestData req)
    {
        var ev = await ReadEventAsync(req);
        var field = FindSantaCounter.FieldFor(ev);
        if (field == null) return await OkJson(req, new { counted = false });

        var now = DateTime.UtcNow;
        if (!Accept(ClientKey(req), ev!, now)) return await OkJson(req, new { counted = false });

        var date = FindSantaCounter.DateKey(now);
        try
        {
            if (_cosmos.IsAvailable) await IncrementCosmosAsync(date, field, now);
            else Demo.Add(date, field, now);
            return await OkJson(req, new { counted = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Find Santa counter could not record {event}", ev);
            return await OkJson(req, new { counted = false });
        }
    }

    private async Task<HttpResponseData> Read(HttpRequestData req)
    {
        if (!IsAdmin(req)) return await ErrorJson(req, HttpStatusCode.Unauthorized, "Unauthorized");

        var now = DateTime.UtcNow;
        var today = FindSantaCounter.DateKey(now);
        try
        {
            List<FindSantaDay> days;
            string storage;
            if (_cosmos.IsAvailable)
            {
                days = await _cosmos.QueryAsync<FindSantaDay>(Container,
                    new QueryDefinition("SELECT * FROM c WHERE c.kind = @k").WithParameter("@k", "find-santa-day"));
                storage = "cosmos";
            }
            else
            {
                days = Demo.Snapshot();
                storage = "memory";
            }

            return await OkJson(req, FindSantaCounter.Report(days, today, storage));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Find Santa stats could not be read");
            return await ErrorJson(req, HttpStatusCode.ServiceUnavailable,
                "Find Santa counts could not be read. The settings container in villagedb may be missing.");
        }
    }

    private static bool Accept(string clientKey, string ev, DateTime utcNow)
    {
        // No usable address (local tools, or a proxy that stripped it): the
        // global cap is the only limit, so real plays are not hidden.
        if (clientKey == "unknown") return Global.AllowFlood(utcNow, GlobalPerMinute);

        // The visitor's own limit is checked first, so someone already over it
        // cannot use up the shared allowance and crowd out other players.
        SweepIdleGates(utcNow);
        var gate = Gates.GetOrAdd(clientKey, _ => new FindSantaGate());
        if (!gate.Allow(ev, utcNow)) return false;
        return Global.AllowFlood(utcNow, GlobalPerMinute);
    }

    // Forget an address once it has been quiet for GateIdle. Runs at most once a
    // minute, and only one request does the sweep.
    private static void SweepIdleGates(DateTime utcNow)
    {
        var next = Interlocked.Read(ref _nextSweepTicks);
        if (utcNow.Ticks < next) return;
        if (Interlocked.CompareExchange(ref _nextSweepTicks, utcNow.AddMinutes(1).Ticks, next) != next) return;

        foreach (var pair in Gates)
        {
            if (pair.Value.IdleLongerThan(utcNow, GateIdle))
                Gates.TryRemove(pair);
        }
    }

    private async Task IncrementCosmosAsync(string date, string field, DateTime utc)
    {
        var id = "find-santa-" + date;
        var pk = new PartitionKey(Partition);
        var container = _cosmos.GetContainer(Container);
        var patch = new[]
        {
            PatchOperation.Increment("/" + field, 1),
            PatchOperation.Set("/updatedAt", utc.ToString("o"))
        };

        try
        {
            await container.PatchItemAsync<FindSantaDay>(id, pk, patch);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            var doc = new FindSantaDay
            {
                Id = id,
                PartitionKey = Partition,
                Kind = "find-santa-day",
                Date = date,
                UpdatedAt = utc.ToString("o")
            };
            FindSantaCounter.Bump(doc, field);
            try
            {
                await container.CreateItemAsync(doc, pk);
            }
            catch (CosmosException conflict) when (conflict.StatusCode == HttpStatusCode.Conflict)
            {
                await container.PatchItemAsync<FindSantaDay>(id, pk, patch);
            }
        }
    }

    private static async Task<string?> ReadEventAsync(HttpRequestData req)
    {
        var buf = new char[MaxBodyChars + 1];
        int n;
        using (var reader = new StreamReader(req.Body))
            n = await reader.ReadBlockAsync(buf, 0, buf.Length);
        if (n == 0 || n > MaxBodyChars) return null;

        try
        {
            var body = JsonSerializer.Deserialize<EventBody>(new string(buf, 0, n), JsonOpts);
            return body?.Event?.Trim().ToLowerInvariant();
        }
        catch
        {
            return null;
        }
    }

    // The connection address is kept in memory only until it has been quiet for
    // 10 minutes, then forgotten. It is never written to Cosmos or returned to the admin page.
    private static string ClientKey(HttpRequestData req)
    {
        var http = req.FunctionContext.GetHttpContext();
        // A public socket address is the visitor. Otherwise use the LAST
        // X-Forwarded-For entry: Azure's front end appends the real client there,
        // after anything the caller sent. CLIENT-IP and X-Original-For are not used,
        // because nothing guarantees the platform overwrites a caller-supplied value.
        return FindSantaClient.Key(
            http?.Connection.RemoteIpAddress,
            HeaderRaw(req, "X-Forwarded-For"));
    }

    private static string? HeaderRaw(HttpRequestData req, string name)
    {
        var http = req.FunctionContext.GetHttpContext();
        if (http != null && http.Request.Headers.TryGetValue(name, out var value))
        {
            var text = value.ToString();
            if (!string.IsNullOrWhiteSpace(text)) return text;
        }
        if (req.Headers.TryGetValues(name, out var values))
        {
            var text = values.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(text)) return text;
        }
        return null;
    }

    private sealed class EventBody
    {
        public string? Event { get; set; }
    }
}

public static class FindSantaCounter
{
    private static readonly TimeZoneInfo Eastern = LoadEastern();

    public static string? FieldFor(string? ev) => ev switch
    {
        "start" => "plays",
        "found" => "santasFound",
        "complete" => "completions",
        _ => null
    };

    // Village local date, so "today" matches Ohio even late in the evening.
    public static string DateKey(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Eastern)
            .ToString("yyyy-MM-dd");

    public static void Bump(FindSantaDay day, string field)
    {
        if (field == "plays") day.Plays++;
        else if (field == "santasFound") day.SantasFound++;
        else if (field == "completions") day.Completions++;
    }

    public static object Report(IEnumerable<FindSantaDay> days, string today, string storage)
    {
        var list = days
            .Where(d => !string.IsNullOrEmpty(d.Date))
            .GroupBy(d => d.Date)
            .Select(g => new FindSantaDay
            {
                Date = g.Key,
                Plays = g.Sum(d => d.Plays),
                SantasFound = g.Sum(d => d.SantasFound),
                Completions = g.Sum(d => d.Completions)
            })
            .OrderByDescending(d => d.Date)
            .ToList();

        var todayRow = list.FirstOrDefault(d => d.Date == today);
        return new
        {
            timezone = "America/New_York",
            today,
            storage,
            totals = new
            {
                plays = list.Sum(d => d.Plays),
                santasFound = list.Sum(d => d.SantasFound),
                completions = list.Sum(d => d.Completions)
            },
            todayCounts = new
            {
                plays = todayRow?.Plays ?? 0,
                santasFound = todayRow?.SantasFound ?? 0,
                completions = todayRow?.Completions ?? 0
            },
            days = list.Select(d => new
            {
                date = d.Date,
                plays = d.Plays,
                santasFound = d.SantasFound,
                completions = d.Completions
            })
        };
    }

    private static TimeZoneInfo LoadEastern()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"); }
    }
}

// Picks a per-visitor address for the rate limit. Loopback and private
// addresses are not visitors on this host, so they fall through to "unknown".
public static class FindSantaClient
{
    public static string Key(IPAddress? remote, string? forwardedFor)
    {
        return FormatPublic(remote)
            ?? FormatPublic(forwardedFor)
            ?? "unknown";
    }

    private static string? FormatPublic(IPAddress? ip)
    {
        if (ip == null) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (!IsPublic(ip)) return null;
        return ip.ToString();
    }

    private static string? FormatPublic(string? raw)
    {
        var text = LastAddress(raw);
        if (text == null || !IPAddress.TryParse(text, out var ip)) return null;
        return FormatPublic(ip);
    }

    // The last address is the one a proxy appended. The first can be spoofed.
    private static string? LastAddress(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var parts = raw.Split(',');
        var last = parts[parts.Length - 1].Trim();
        if (last.Length == 0) return null;
        if (last.StartsWith('[') && last.Contains("]:", StringComparison.Ordinal))
            return last[1..last.IndexOf("]:", StringComparison.Ordinal)];
        var colon = last.LastIndexOf(':');
        if (colon > 0 && last.IndexOf(':') == colon && int.TryParse(last[(colon + 1)..], out _))
            last = last[..colon];
        return last;
    }

    private static bool IsPublic(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return false;
        if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false;
        if (ip.IsIPv6LinkLocal) return false;

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = ip.GetAddressBytes();
            if ((b[0] & 0xfe) == 0xfc) return false; // unique local fc00::/7
            return true;
        }

        var v4 = ip.GetAddressBytes();
        if (v4[0] == 10) return false;
        if (v4[0] == 172 && v4[1] >= 16 && v4[1] <= 31) return false;
        if (v4[0] == 192 && v4[1] == 168) return false;
        if (v4[0] == 169 && v4[1] == 254) return false;
        if (v4[0] == 100 && v4[1] >= 64 && v4[1] <= 127) return false; // carrier NAT
        return true;
    }
}

// Per-address limit over a 10-minute window. The caps are high on purpose:
// a home, school, library or phone carrier can put many players behind one
// address. The game page already ignores double clicks and repeat finds, so
// there is no per-event "too soon" rule here.
public sealed class FindSantaGate
{
    public const int MaxStarts = 150;
    public const int MaxFound = 750;
    public const int MaxCompletes = 150;

    private readonly Queue<Hit> _hits = new();
    private readonly object _lock = new();
    private DateTime _lastSeen = DateTime.MinValue;
    private readonly record struct Hit(DateTime At, string Event);

    public bool IdleLongerThan(DateTime utcNow, TimeSpan idle)
    {
        lock (_lock) return utcNow - _lastSeen > idle;
    }

    public bool Allow(string ev, DateTime utcNow)
    {
        lock (_lock)
        {
            _lastSeen = utcNow;
            DropOlderThan(utcNow, TimeSpan.FromMinutes(10));

            var starts = 0;
            var found = 0;
            var done = 0;
            foreach (var h in _hits)
            {
                if (h.Event == "start") starts++;
                else if (h.Event == "found") found++;
                else if (h.Event == "complete") done++;
            }

            var ok = ev switch
            {
                "start" => starts < MaxStarts,
                "found" => found < MaxFound,
                "complete" => done < MaxCompletes,
                _ => false
            };
            if (!ok) return false;
            _hits.Enqueue(new Hit(utcNow, ev));
            return true;
        }
    }

    // A simple "at most N a minute" cap, used for the cap shared by all callers.
    public bool AllowFlood(DateTime utcNow, int perMinute)
    {
        lock (_lock)
        {
            DropOlderThan(utcNow, TimeSpan.FromMinutes(1));
            if (_hits.Count >= perMinute) return false;
            _hits.Enqueue(new Hit(utcNow, "flood"));
            return true;
        }
    }

    private void DropOlderThan(DateTime utcNow, TimeSpan window)
    {
        while (_hits.Count > 0 && utcNow - _hits.Peek().At > window) _hits.Dequeue();
    }
}

public sealed class FindSantaMemory
{
    private readonly object _lock = new();
    private readonly Dictionary<string, FindSantaDay> _days = new();

    public void Add(string date, string field, DateTime utc)
    {
        lock (_lock)
        {
            if (!_days.TryGetValue(date, out var day))
            {
                day = new FindSantaDay
                {
                    Id = "find-santa-" + date,
                    PartitionKey = "settings",
                    Kind = "find-santa-day",
                    Date = date
                };
                _days[date] = day;
            }
            FindSantaCounter.Bump(day, field);
            day.UpdatedAt = utc.ToString("o");
        }
    }

    public List<FindSantaDay> Snapshot()
    {
        lock (_lock)
        {
            return _days.Values.Select(d => new FindSantaDay
            {
                Id = d.Id,
                PartitionKey = d.PartitionKey,
                Kind = d.Kind,
                Date = d.Date,
                Plays = d.Plays,
                SantasFound = d.SantasFound,
                Completions = d.Completions,
                UpdatedAt = d.UpdatedAt
            }).ToList();
        }
    }
}
