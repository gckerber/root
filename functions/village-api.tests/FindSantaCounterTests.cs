using System.Net;
using SaintLouisvilleApi.Functions;
using Xunit;

namespace SaintLouisvilleApi.Tests;

public class FindSantaCounterTests
{
    [Theory]
    [InlineData("start", "plays")]
    [InlineData("found", "santasFound")]
    [InlineData("complete", "completions")]
    [InlineData("reset", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FieldFor_only_counts_game_events(string? ev, string? field)
    {
        Assert.Equal(field, FindSantaCounter.FieldFor(ev));
    }

    [Fact]
    public void DateKey_uses_eastern_time()
    {
        // 04:30 UTC is still the previous evening in Ohio (EST, UTC-5).
        var late = new DateTime(2026, 12, 5, 4, 30, 0, DateTimeKind.Utc);
        Assert.Equal("2026-12-04", FindSantaCounter.DateKey(late));

        var midnight = new DateTime(2026, 12, 5, 5, 0, 0, DateTimeKind.Utc);
        Assert.Equal("2026-12-05", FindSantaCounter.DateKey(midnight));
    }

    [Fact]
    public void Gate_drops_rapid_repeats_and_still_counts_a_slow_game()
    {
        var gate = new FindSantaGate();
        var t = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);

        Assert.True(gate.Allow("start", t));
        Assert.False(gate.Allow("start", t.AddSeconds(1)));
        // A different event does not have to wait out the repeat gap.
        Assert.True(gate.Allow("found", t.AddSeconds(1)));

        // Finds can arrive long after the start. A walk around the village is not a replay.
        t = t.AddMinutes(25);
        for (var i = 0; i < 5; i++)
        {
            Assert.True(gate.Allow("found", t));
            t = t.AddSeconds(2);
        }
        Assert.True(gate.Allow("complete", t));
        Assert.False(gate.Allow("complete", t.AddSeconds(1)));
        Assert.True(gate.Allow("start", t.AddSeconds(2.1)));
    }

    [Fact]
    public void Gate_caps_a_burst_of_finds()
    {
        var gate = new FindSantaGate();
        var t = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 80; i++)
        {
            Assert.True(gate.Allow("found", t));
            t = t.AddSeconds(2.1);
        }
        Assert.False(gate.Allow("found", t));
    }

    [Fact]
    public void Gate_counts_a_finish_immediately_after_the_last_find()
    {
        var gate = new FindSantaGate();
        var t = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);
        Assert.True(gate.Allow("found", t));
        Assert.True(gate.Allow("complete", t));
        Assert.False(gate.Allow("complete", t.AddSeconds(1)));
    }

    [Fact]
    public void ClientKey_uses_a_public_address_and_ignores_loopback()
    {
        var visitor = IPAddress.Parse("203.0.113.10");
        Assert.Equal("203.0.113.10", FindSantaClient.Key(visitor, "198.51.100.4", "127.0.0.1"));

        // The worker socket and X-Original-For are loopback. CLIENT-IP is the visitor.
        Assert.Equal("198.51.100.8", FindSantaClient.Key(IPAddress.Loopback, "198.51.100.8", "127.0.0.1"));

        // A spoofed address at the front of the header does not win.
        Assert.Equal("203.0.113.9", FindSantaClient.Key(IPAddress.Loopback, "1.2.3.4, 203.0.113.9", "127.0.0.1"));

        // Nothing public, so every caller shares the loose cap instead of one strict gate.
        Assert.Equal("unknown", FindSantaClient.Key(IPAddress.Loopback, "127.0.0.1", "::1"));
        Assert.Equal("unknown", FindSantaClient.Key(IPAddress.Parse("10.1.2.3"), null, "192.168.1.1"));

        Assert.Equal("203.0.113.44", FindSantaClient.Key(IPAddress.IPv6Loopback, null, "203.0.113.44"));
    }

    [Fact]
    public void Memory_totals_add_up_by_day()
    {
        var mem = new FindSantaMemory();
        var day1 = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);
        var day2 = new DateTime(2026, 12, 5, 18, 0, 0, DateTimeKind.Utc);
        mem.Add("2026-12-04", "plays", day1);
        mem.Add("2026-12-04", "plays", day1);
        mem.Add("2026-12-04", "santasFound", day1);
        mem.Add("2026-12-05", "plays", day2);
        mem.Add("2026-12-05", "completions", day2);

        var report = FindSantaCounter.Report(mem.Snapshot(), "2026-12-05", "memory");
        var json = System.Text.Json.JsonSerializer.Serialize(report);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(3, root.GetProperty("totals").GetProperty("plays").GetInt32());
        Assert.Equal(1, root.GetProperty("totals").GetProperty("santasFound").GetInt32());
        Assert.Equal(1, root.GetProperty("totals").GetProperty("completions").GetInt32());
        Assert.Equal(1, root.GetProperty("todayCounts").GetProperty("plays").GetInt32());
        Assert.Equal(0, root.GetProperty("todayCounts").GetProperty("santasFound").GetInt32());
        Assert.Equal("2026-12-05", root.GetProperty("days")[0].GetProperty("date").GetString());
        Assert.Equal("memory", root.GetProperty("storage").GetString());
    }
}
