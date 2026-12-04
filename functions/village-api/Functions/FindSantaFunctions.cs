// Functions/FindSantaFunctions.cs
// Anonymous counters for the Find Santa holiday game.
// POST /api/find-santa  { "event": "start" | "found" | "complete" }  — public, increments only
// GET  /api/find-santa  — admin (x-admin-key), daily totals and overall totals
// There is no update or delete: the counts cannot be reset through the API.
using System.Collections.Concurrent;
using System.Net;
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
    private static readonly FindSantaGate Flood = new();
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
        // No address (local tools, or a proxy that stripped it): don't make every
        // visitor share one strict bucket. A loose cap still stops a flood.
        if (clientKey == "unknown") return Flood.AllowFlood(utcNow);

        if (Gates.Count > 5000) Gates.Clear();
        var gate = Gates.GetOrAdd(clientKey, _ => new FindSantaGate());
        return gate.Allow(ev, utcNow);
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

    // Connection address is kept in memory for a few minutes to ignore rapid repeats.
    // It is never written to Cosmos or returned to the admin page.
    private static string ClientKey(HttpRequestData req)
    {
        // The Functions host records the real connection in X-Original-For and
        // drops a caller-supplied X-Forwarded-For, so that header is only a fallback.
        var original = HeaderAddress(req, "X-Original-For");
        if (original != null) return original;
        var forwarded = HeaderAddress(req, "X-Forwarded-For");
        if (forwarded != null) return forwarded;

        var remote = req.FunctionContext.GetHttpContext()?.Connection.RemoteIpAddress;
        if (remote != null)
        {
            if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
            return remote.ToString();
        }
        return "unknown";
    }

    private static string? HeaderAddress(HttpRequestData req, string name)
    {
        var http = req.FunctionContext.GetHttpContext();
        if (http != null && http.Request.Headers.TryGetValue(name, out var value))
        {
            var parsed = FirstAddress(value.ToString());
            if (parsed != null) return parsed;
        }
        if (req.Headers.TryGetValues(name, out var values))
            return FirstAddress(values.FirstOrDefault());
        return null;
    }

    private static string? FirstAddress(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var first = raw.Split(',')[0].Trim();
        if (first.Length == 0) return null;
        if (first.StartsWith('[') && first.Contains("]:", StringComparison.Ordinal))
            return first[1..first.IndexOf("]:", StringComparison.Ordinal)];
        var colon = first.LastIndexOf(':');
        if (colon > 0 && first.IndexOf(':') == colon && int.TryParse(first[(colon + 1)..], out _))
            first = first[..colon];
        return first;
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

// Per-connection limit. Caps and a short gap stop a script, without dropping a
// real game that takes a long time to walk between Santas.
public sealed class FindSantaGate
{
    private readonly Queue<Hit> _hits = new();
    private readonly object _lock = new();
    private DateTime _lastAt;
    private readonly record struct Hit(DateTime At, string Event);

    public bool Allow(string ev, DateTime utcNow)
    {
        lock (_lock)
        {
            DropOlderThan(utcNow, TimeSpan.FromMinutes(10));
            // Two seconds blocks a tight loop. A second person on the same
            // connection can still start a moment later.
            if (_lastAt != default && (utcNow - _lastAt).TotalSeconds < 2) return false;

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
                "start" => starts < 20,
                "found" => found < 80,
                "complete" => done < 20,
                _ => false
            };
            if (!ok) return false;
            _hits.Enqueue(new Hit(utcNow, ev));
            _lastAt = utcNow;
            return true;
        }
    }

    // Used only when callers cannot be told apart. High on purpose so one
    // missing address does not hide real plays.
    public bool AllowFlood(DateTime utcNow)
    {
        lock (_lock)
        {
            DropOlderThan(utcNow, TimeSpan.FromMinutes(1));
            if (_hits.Count >= 300) return false;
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
