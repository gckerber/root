using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using SaintLouisvilleApi.Services;

namespace SaintLouisvilleApi.Functions;

public class AdminLoginFunctions : FunctionBase
{
    private readonly LoginRateLimiter _limiter;

    public AdminLoginFunctions(LoginRateLimiter limiter, ILogger<AdminLoginFunctions> logger) : base(logger)
    {
        _limiter = limiter;
    }

    private sealed class LoginRequest
    {
        public string? Username { get; set; }
        public string? Password { get; set; }
    }

    [Function("AdminLogin")]
    public async Task<HttpResponseData> Login(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", "options", Route = "admin-login")] HttpRequestData req)
    {
        if (req.Method == "OPTIONS") return Cors(req);

        var body = await ReadBodyAsync<LoginRequest>(req);
        var username = (body?.Username ?? "").Trim();
        var password = body?.Password ?? "";
        var decision = await _limiter.RecordAsync(PlatformAddress(req), username, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if (decision == RateDecision.Unavailable)
            return await ErrorJson(req, HttpStatusCode.ServiceUnavailable, "Sign-in is temporarily unavailable. Please try again shortly.", noStore: true);
        if (decision == RateDecision.Blocked)
            return await ErrorJson(req, HttpStatusCode.TooManyRequests, "Too many sign-in attempts. Please wait 10 minutes.", noStore: true);

        if (username.Length == 0 || username.Length > 100 || password.Length == 0 || password.Length > 200)
            return await ErrorJson(req, HttpStatusCode.BadRequest, "Username and password are required.", noStore: true);

        var problem = AdminSession.ConfigurationProblem();
        if (problem != null)
        {
            _logger.LogWarning("Admin sign-in is not configured: {Problem}", problem);
            return await ErrorJson(req, HttpStatusCode.ServiceUnavailable, "Sign-in is not configured on the server yet.", noStore: true);
        }

        if (!AdminSession.TryIssue(username, password, out var token, out var role, out var expiresAt))
        {
            _logger.LogInformation("Admin sign-in failed");
            return await ErrorJson(req, HttpStatusCode.Unauthorized, "Invalid username or password", noStore: true);
        }

        await _limiter.ClearUsernameAsync(username);
        _logger.LogInformation("Admin sign-in succeeded for role {Role}", role);
        return await OkJson(req, new { token, role, expiresAt = expiresAt.ToString("o") }, noStore: true);
    }

    [Function("AdminSessionInfo")]
    public async Task<HttpResponseData> Session(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "options", Route = "admin-session")] HttpRequestData req)
    {
        if (req.Method == "OPTIONS") return Cors(req);
        var access = AdminSession.AuthenticateRequest(req);
        if (access.Kind == AccessKind.Expired)
            return await ErrorJson(req, HttpStatusCode.Unauthorized, "Your session expired. Sign in again.", noStore: true, code: AdminSession.SessionExpiredCode);
        if (access.Kind != AccessKind.Authorized)
            return await ErrorJson(req, HttpStatusCode.Unauthorized, "Unauthorized", noStore: true);
        return await OkJson(req, new { role = access.Role, expiresAt = access.ExpiresAt?.ToString("o") }, noStore: true);
    }

    // Only headers the platform overwrites. A caller-supplied X-Forwarded-For is ignored.
    private static string? PlatformAddress(HttpRequestData req) =>
        ClientAddress.FromPlatformHeaders(Header(req, "X-Client-IP"), Header(req, "Client-IP"));

    private static string? Header(HttpRequestData req, string name) =>
        req.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
}
