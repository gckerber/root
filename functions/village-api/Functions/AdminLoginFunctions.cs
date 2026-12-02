using System.Collections.Concurrent;
using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using SaintLouisvilleApi.Services;

namespace SaintLouisvilleApi.Functions;

public class AdminLoginFunctions : FunctionBase
{
    private const int MaxAttempts = 20;
    private static readonly ConcurrentDictionary<string, Attempt> Attempts = new();

    public AdminLoginFunctions(ILogger<AdminLoginFunctions> logger) : base(logger) { }

    private sealed class LoginRequest
    {
        public string? Username { get; set; }
        public string? Password { get; set; }
    }

    private readonly record struct Attempt(int Count, long Start);

    [Function("AdminLogin")]
    public async Task<HttpResponseData> Login(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", "options", Route = "admin-login")] HttpRequestData req)
    {
        if (req.Method == "OPTIONS") return Cors(req);

        var ip = ClientIp(req);
        if (TooMany(ip))
            return await ErrorJson(req, HttpStatusCode.TooManyRequests, "Too many sign-in attempts. Please wait 10 minutes.", noStore: true);

        var body = await ReadBodyAsync<LoginRequest>(req);
        var username = (body?.Username ?? "").Trim();
        var password = body?.Password ?? "";
        if (username.Length == 0 || username.Length > 100 || password.Length == 0 || password.Length > 200)
            return await ErrorJson(req, HttpStatusCode.BadRequest, "Username and password are required.", noStore: true);

        if (!AdminSession.PasswordsConfigured() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ADMIN_API_KEY")))
            return await ErrorJson(req, HttpStatusCode.ServiceUnavailable, "Sign-in is not configured on the server yet.", noStore: true);

        if (!AdminSession.TryIssue(username, password, out var token, out var role, out var expiresAt))
        {
            _logger.LogInformation("Admin sign-in failed");
            return await ErrorJson(req, HttpStatusCode.Unauthorized, "Invalid username or password", noStore: true);
        }

        Attempts.TryRemove(ip, out _);
        _logger.LogInformation("Admin sign-in succeeded for role {Role}", role);
        return await OkJson(req, new { token, role, expiresAt = expiresAt.ToString("o") }, noStore: true);
    }

    private static string ClientIp(HttpRequestData req)
    {
        if (req.Headers.TryGetValues("x-forwarded-for", out var values))
        {
            var first = values.FirstOrDefault()?.Split(',')[0].Trim();
            if (!string.IsNullOrEmpty(first)) return first;
        }
        return "unknown";
    }

    private static bool TooMany(string ip)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var window = 10 * 60 * 1000L;
        var next = Attempts.AddOrUpdate(
            ip,
            _ => new Attempt(1, now),
            (_, cur) => now - cur.Start > window ? new Attempt(1, now) : new Attempt(cur.Count + 1, cur.Start));
        return next.Count > MaxAttempts;
    }
}
