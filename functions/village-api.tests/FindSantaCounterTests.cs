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
    public void Gate_counts_a_whole_classroom_starting_at_once()
    {
        // 25 players behind one school address press Start in the same second.
        var gate = new FindSantaGate();
        var t = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 25; i++) Assert.True(gate.Allow("start", t));
        for (var i = 0; i < 25; i++) Assert.True(gate.Allow("found", t));
        for (var i = 0; i < 25; i++) Assert.True(gate.Allow("complete", t));
    }

    [Fact]
    public void Gate_caps_each_event_within_ten_minutes_then_recovers()
    {
        var gate = new FindSantaGate();
        var t = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < FindSantaGate.MaxStarts; i++) Assert.True(gate.Allow("start", t));
        Assert.False(gate.Allow("start", t.AddMinutes(9)));

        // Other events have their own caps.
        Assert.True(gate.Allow("found", t.AddMinutes(9)));

        // After the window passes, starts count again.
        Assert.True(gate.Allow("start", t.AddMinutes(10).AddSeconds(1)));
    }

    [Fact]
    public void Gate_reports_when_it_has_been_idle()
    {
        var gate = new FindSantaGate();
        var t = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);
        gate.Allow("start", t);
        Assert.False(gate.IdleLongerThan(t.AddMinutes(9), TimeSpan.FromMinutes(10)));
        Assert.True(gate.IdleLongerThan(t.AddMinutes(11), TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Global_cap_limits_events_per_minute()
    {
        var cap = new FindSantaGate();
        var t = new DateTime(2026, 12, 4, 18, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 600; i++) Assert.True(cap.AllowFlood(t, 600));
        Assert.False(cap.AllowFlood(t.AddSeconds(30), 600));
        Assert.True(cap.AllowFlood(t.AddMinutes(1).AddSeconds(1), 600));
    }

    [Fact]
    public void ClientKey_uses_a_public_socket_or_the_last_forwarded_address()
    {
        var visitor = IPAddress.Parse("203.0.113.10");
        Assert.Equal("203.0.113.10", FindSantaClient.Key(visitor, "198.51.100.4"));

        // The worker socket is loopback. The address Azure appended (last) is the visitor.
        Assert.Equal("198.51.100.8", FindSantaClient.Key(IPAddress.Loopback, "198.51.100.8:51234"));

        // A spoofed address at the front of the header does not win.
        Assert.Equal("203.0.113.9", FindSantaClient.Key(IPAddress.Loopback, "1.2.3.4, 203.0.113.9:443"));

        // Nothing public, so the shared global cap is the only limit.
        Assert.Equal("unknown", FindSantaClient.Key(IPAddress.Loopback, "127.0.0.1"));
        Assert.Equal("unknown", FindSantaClient.Key(IPAddress.Parse("10.1.2.3"), null));

        Assert.Equal("2001:db8::5", FindSantaClient.Key(IPAddress.IPv6Loopback, "[2001:db8::5]:443"));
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
