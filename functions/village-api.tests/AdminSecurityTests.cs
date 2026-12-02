using SaintLouisvilleApi.Services;
using Xunit;

namespace SaintLouisvilleApi.Tests;

public class AdminSecurityTests
{
    private const string ApiKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";
    private const string SessionSecret = "ssssssssssssssssssssssssssssssssssssssss";
    private static readonly DateTimeOffset Expires = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    [Fact]
    public void ExpiredTokenIsRejectedAndACurrentTokenKeepsItsRole()
    {
        var token = AdminSession.IssueToken(AdminAreas.Village, SessionSecret, Expires);
        var current = AdminSession.ReadToken(token, SessionSecret, Expires.AddSeconds(-1));
        Assert.Equal(AccessKind.Authorized, current.Kind);
        Assert.Equal(AdminAreas.Village, current.Role);
        Assert.Equal(AccessKind.Expired, AdminSession.ReadToken(token, SessionSecret, Expires).Kind);
    }

    [Fact]
    public void ChangingTheTokenRoleBreaksTheSignature()
    {
        var token = AdminSession.IssueToken(AdminAreas.Village, SessionSecret, Expires);
        var chars = token.ToCharArray();
        chars[0] = chars[0] == 'A' ? 'B' : 'A';
        var tampered = new string(chars);
        Assert.Equal(AccessKind.None, AdminSession.ReadToken(tampered, SessionSecret, Expires.AddSeconds(-1)).Kind);
    }

    [Fact]
    public void ATokenSignedWithTheApiKeyIsNotASession()
    {
        var forged = AdminSession.IssueToken(AdminAreas.Admin, ApiKey, Expires);
        var access = AdminSession.Authenticate(forged, ApiKey, SessionSecret, Expires.AddSeconds(-1));
        Assert.Equal(AccessKind.None, access.Kind);

        var script = AdminSession.Authenticate(ApiKey, ApiKey, SessionSecret, Expires.AddSeconds(-1));
        Assert.Equal(AccessKind.Authorized, script.Kind);
        Assert.Equal(AdminAreas.Admin, script.Role);
        Assert.Null(script.ExpiresAt);
    }

    [Fact]
    public void PasswordEqualToTheApiKeyCannotSignIn()
    {
        var accounts = new List<SignInAccount> { new("admin", ApiKey, AdminAreas.Admin) };
        Assert.False(AdminSession.IsAcceptablePassword(ApiKey, ApiKey, SessionSecret));
        Assert.NotNull(AdminSession.ConfigurationProblem(ApiKey, SessionSecret, accounts));
        Assert.False(AdminSession.TryMatch("admin", ApiKey, accounts, ApiKey, SessionSecret, out _));
    }

    [Fact]
    public void SessionSecretMustBeNewAndPasswordsMustBeLongEnough()
    {
        var good = new List<SignInAccount> { new("editor", "a-new-village-password", AdminAreas.Village) };
        Assert.Null(AdminSession.ConfigurationProblem(ApiKey, SessionSecret, good));
        Assert.NotNull(AdminSession.ConfigurationProblem(ApiKey, ApiKey, good));
        Assert.NotNull(AdminSession.ConfigurationProblem(ApiKey, "too-short", good));

        var shortPassword = new List<SignInAccount> { new("admin", "short-pass", AdminAreas.Admin) };
        Assert.NotNull(AdminSession.ConfigurationProblem(ApiKey, SessionSecret, shortPassword));
        Assert.False(AdminSession.TryMatch("admin", "short-pass", shortPassword, ApiKey, SessionSecret, out _));
    }

    [Fact]
    public void MatchingAccountReturnsItsRoleAndAWrongPasswordDoesNot()
    {
        var accounts = new List<SignInAccount>
        {
            new("editor", "a-new-village-password", AdminAreas.Village),
            new("officer", "a-new-police-password", AdminAreas.Police),
        };
        Assert.True(AdminSession.TryMatch("officer", "a-new-police-password", accounts, ApiKey, SessionSecret, out var role));
        Assert.Equal(AdminAreas.Police, role);
        Assert.False(AdminSession.TryMatch("officer", "a-new-village-password", accounts, ApiKey, SessionSecret, out _));
    }

    [Fact]
    public void VillageCannotWritePoliceAndPoliceCannotWriteVillage()
    {
        Assert.True(AdminAreas.CanWrite(AdminAreas.Admin, AdminAreas.Village));
        Assert.True(AdminAreas.CanWrite(AdminAreas.Admin, AdminAreas.Police));
        Assert.True(AdminAreas.CanWrite(AdminAreas.Admin, AdminAreas.Admin));
        Assert.True(AdminAreas.CanWrite(AdminAreas.Village, AdminAreas.Village));
        Assert.False(AdminAreas.CanWrite(AdminAreas.Village, AdminAreas.Police));
        Assert.False(AdminAreas.CanWrite(AdminAreas.Village, AdminAreas.Admin));
        Assert.True(AdminAreas.CanWrite(AdminAreas.Police, AdminAreas.Police));
        Assert.False(AdminAreas.CanWrite(AdminAreas.Police, AdminAreas.Village));
        Assert.Equal(AdminAreas.Police, AdminAreas.ForDepartment(" Police "));
        Assert.Equal(AdminAreas.Village, AdminAreas.ForDepartment(null));
        Assert.Equal(AdminAreas.Village, AdminAreas.ForDepartment("village"));
    }

    [Fact]
    public void UploadContainersFollowTheSameSplit()
    {
        Assert.True(AdminAreas.CanUpload(AdminAreas.Village, "minutes"));
        Assert.True(AdminAreas.CanUpload(AdminAreas.Village, "events"));
        Assert.False(AdminAreas.CanUpload(AdminAreas.Village, "pd-hero"));
        Assert.True(AdminAreas.CanUpload(AdminAreas.Police, "pd-hero"));
        Assert.True(AdminAreas.CanUpload(AdminAreas.Police, "officials"));
        Assert.False(AdminAreas.CanUpload(AdminAreas.Police, "ordinances"));
        Assert.False(AdminAreas.CanUpload(AdminAreas.Police, "not-a-container"));
        Assert.True(AdminAreas.CanUpload(AdminAreas.Admin, "village-images"));
    }

    [Fact]
    public void SpoofedForwardedForIsNotAPlatformAddress()
    {
        var spoofed = string.Join(",", Enumerable.Range(1, 40).Select(i => $"198.51.100.{i}"));
        Assert.Null(ClientAddress.Single(spoofed));
        Assert.Null(ClientAddress.FromPlatformHeaders(null, null));
        Assert.Equal("203.0.113.10", ClientAddress.FromPlatformHeaders("203.0.113.10", spoofed));
        Assert.Equal("203.0.113.10", ClientAddress.FromPlatformHeaders(null, "203.0.113.10:54421"));
        Assert.Equal("2001:db8::1", ClientAddress.Normalize("[2001:db8::1]:443"));
        Assert.Null(ClientAddress.FromPlatformHeaders("1.2.3.4, 203.0.113.10", null));
    }

    [Fact]
    public async Task UsernameLimitIsSharedAcrossAddressesAndCase()
    {
        var limiter = new LoginRateLimiter(new MemoryLoginAttemptStore());
        const long now = 1_000_000;
        for (var i = 0; i < LoginRatePolicy.UsernameMax; i++)
            Assert.Equal(RateDecision.Allowed, await limiter.RecordAsync($"203.0.113.{i}", "Admin", now));
        Assert.Equal(RateDecision.Blocked, await limiter.RecordAsync("198.51.100.20", "admin", now));
        Assert.Equal(RateDecision.Allowed, await limiter.RecordAsync("198.51.100.20", "officer", now));

        await limiter.ClearUsernameAsync(" ADMIN ");
        Assert.Equal(RateDecision.Allowed, await limiter.RecordAsync("198.51.100.20", "admin", now));
    }

    [Fact]
    public async Task OneAddressCannotGuessEveryAccount()
    {
        var limiter = new LoginRateLimiter(new MemoryLoginAttemptStore());
        const long now = 5_000_000;
        for (var i = 0; i < LoginRatePolicy.AddressMax; i++)
            Assert.Equal(RateDecision.Allowed, await limiter.RecordAsync("203.0.113.8", "user" + i, now));
        Assert.Equal(RateDecision.Blocked, await limiter.RecordAsync("203.0.113.8", "user-next", now));
        Assert.Equal(RateDecision.Allowed, await limiter.RecordAsync("203.0.113.9", "user-next", now));
    }

    [Fact]
    public async Task MissingPlatformAddressDoesNotOpenANewBucket()
    {
        var limiter = new LoginRateLimiter(new MemoryLoginAttemptStore());
        const long now = 9_000_000;
        for (var i = 0; i < LoginRatePolicy.UsernameMax; i++)
            Assert.Equal(RateDecision.Allowed, await limiter.RecordAsync(null, "admin", now));
        Assert.Equal(RateDecision.Blocked, await limiter.RecordAsync(null, "admin", now));
    }

    [Fact]
    public async Task GlobalLimitSurvivesNewAddressesAndUsernames()
    {
        var limiter = new LoginRateLimiter(new MemoryLoginAttemptStore());
        const long now = 3_000_000;
        for (var i = 0; i < LoginRatePolicy.GlobalMax; i++)
            Assert.Equal(RateDecision.Allowed, await limiter.RecordAsync($"203.0.113.{i % 20}", "user" + i, now));
        Assert.Equal(RateDecision.Blocked, await limiter.RecordAsync("198.51.100.77", "someone-else", now));
    }

    [Fact]
    public async Task AttemptWindowResetsAfterItCloses()
    {
        var store = new MemoryLoginAttemptStore();
        const long start = 100;
        Assert.Equal(1, await store.IncrementAsync("global", start));
        Assert.Equal(2, await store.IncrementAsync("global", start + LoginRatePolicy.WindowMs));
        Assert.Equal(1, await store.IncrementAsync("global", start + LoginRatePolicy.WindowMs + 1));
        Assert.Equal(1, await store.IncrementAsync("user:other", start));
    }
}
