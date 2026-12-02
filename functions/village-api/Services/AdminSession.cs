using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker.Http;

namespace SaintLouisvilleApi.Services;

public enum AccessKind
{
    None,
    Expired,
    Authorized
}

public readonly record struct Access(AccessKind Kind, string Role, DateTimeOffset? ExpiresAt)
{
    public static Access None { get; } = new(AccessKind.None, "", null);
    public static Access Expired { get; } = new(AccessKind.Expired, "", null);
}

public readonly record struct SignInAccount(string Username, string Password, string Role);

// Village editors and police editors do not share writes. The script key is full admin.
public static class AdminAreas
{
    public const string Admin = "admin";
    public const string Village = "village";
    public const string Police = "police";

    private static readonly HashSet<string> UploadContainers = new(StringComparer.Ordinal)
    {
        "minutes", "ordinances", "photos", "hero", "officials", "events", "pd-hero", "village-images"
    };

    // Records with no department are village records. The admin UI treats anything
    // other than "police" the same way.
    public static string ForDepartment(string? department) =>
        string.Equals(department?.Trim(), Police, StringComparison.OrdinalIgnoreCase) ? Police : Village;

    public static bool CanWrite(string role, string area)
    {
        if (role == Admin) return area is Admin or Village or Police;
        if (area == Admin) return false;
        return role == area;
    }

    public static bool CanUpload(string role, string? container)
    {
        if (string.IsNullOrWhiteSpace(container)) return false;
        var name = container.Trim().ToLowerInvariant();
        if (!UploadContainers.Contains(name)) return false;
        if (role == Admin) return true;
        if (name is "events" or "officials") return role is Village or Police;
        if (name == "pd-hero") return role == Police;
        if (name is "minutes" or "ordinances" or "photos" or "hero" or "village-images")
            return role == Village;
        return false;
    }
}

// Browser sign-in. Passwords and the session signing key stay in function app settings.
// The browser receives a signed token, not ADMIN_API_KEY. Scripts may still send that key.
public static class AdminSession
{
    public const int SessionHours = 12;
    public const int MinPasswordLength = 12;
    public const int MinSessionSecretLength = 32;
    public const string SessionExpiredCode = "session_expired";

    public static bool TryIssue(string username, string password, out string token, out string role, out DateTimeOffset expiresAt)
    {
        token = "";
        role = "";
        expiresAt = default;
        var apiKey = ApiKey();
        var sessionSecret = SessionSecret();
        var accounts = AccountsFromEnvironment();
        if (ConfigurationProblem(apiKey, sessionSecret, accounts) != null) return false;
        if (!TryMatch(username, password, accounts, apiKey, sessionSecret, out role)) return false;
        expiresAt = DateTimeOffset.UtcNow.AddHours(SessionHours);
        token = IssueToken(role, sessionSecret, expiresAt);
        return true;
    }

    public static string? ConfigurationProblem() =>
        ConfigurationProblem(ApiKey(), SessionSecret(), AccountsFromEnvironment());

    public static string? ConfigurationProblem(string apiKey, string sessionSecret, IReadOnlyList<SignInAccount> accounts)
    {
        if (apiKey.Length == 0)
            return "ADMIN_API_KEY is not set.";
        if (sessionSecret.Length < MinSessionSecretLength)
            return "ADMIN_SESSION_SECRET must be a new random value of at least 32 characters.";
        if (FixedEqual(sessionSecret, apiKey))
            return "ADMIN_SESSION_SECRET must be different from ADMIN_API_KEY. The previous admin site sent that key to browsers.";
        var any = false;
        foreach (var account in accounts)
        {
            if (account.Username.Length == 0 || account.Password.Length == 0) continue;
            if (!IsAcceptablePassword(account.Password, apiKey, sessionSecret))
                return "A sign-in password is shorter than 12 characters or matches ADMIN_API_KEY or ADMIN_SESSION_SECRET. Set a new password. Do not reuse a password that was compiled into the old admin website.";
            any = true;
        }
        if (!any) return "No sign-in passwords are configured.";
        return null;
    }

    // Rejects the old arrangement where the admin password and the API key were the same value,
    // because that value was shipped in the admin website.
    public static bool IsAcceptablePassword(string password, string apiKey, string sessionSecret)
    {
        if (password.Length < MinPasswordLength) return false;
        if (apiKey.Length > 0 && FixedEqual(password, apiKey)) return false;
        if (sessionSecret.Length > 0 && FixedEqual(password, sessionSecret)) return false;
        return true;
    }

    public static bool TryMatch(
        string username,
        string password,
        IReadOnlyList<SignInAccount> accounts,
        string apiKey,
        string sessionSecret,
        out string role)
    {
        role = "";
        var givenUser = Sha(username);
        var givenPass = Sha(password);
        var dummy = Sha("disabled-account");
        string? found = null;
        foreach (var account in accounts)
        {
            var acceptable = account.Username.Length > 0
                && IsAcceptablePassword(account.Password, apiKey, sessionSecret);
            var userOk = FixedBytes(givenUser, acceptable ? Sha(account.Username) : dummy);
            var passOk = FixedBytes(givenPass, acceptable ? Sha(account.Password) : dummy);
            if (acceptable && userOk && passOk) found = account.Role;
        }
        if (found == null) return false;
        role = found;
        return true;
    }

    public static string IssueToken(string role, string sessionSecret, DateTimeOffset expiresAt)
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["role"] = role,
            ["exp"] = expiresAt.ToUnixTimeSeconds(),
        });
        var body = Base64Url(Encoding.UTF8.GetBytes(payload));
        return body + "." + Sign(body, sessionSecret);
    }

    public static Access Authenticate(string presented, string apiKey, string sessionSecret, DateTimeOffset now)
    {
        if (presented.Length == 0 || apiKey.Length == 0) return Access.None;
        if (FixedEqual(presented, apiKey))
            return new Access(AccessKind.Authorized, AdminAreas.Admin, null);
        if (sessionSecret.Length < MinSessionSecretLength || FixedEqual(sessionSecret, apiKey))
            return Access.None;
        return ReadToken(presented, sessionSecret, now);
    }

    public static Access AuthenticateRequest(HttpRequestData req, DateTimeOffset? now = null)
    {
        var presented = "";
        if (req.Headers.TryGetValues("x-admin-key", out var values))
            presented = values.FirstOrDefault() ?? "";
        return Authenticate(presented, ApiKey(), SessionSecret(), now ?? DateTimeOffset.UtcNow);
    }

    public static Access ReadToken(string token, string sessionSecret, DateTimeOffset now)
    {
        var parts = token.Split('.');
        if (parts.Length != 2) return Access.None;
        if (!FixedEqual(parts[1], Sign(parts[0], sessionSecret))) return Access.None;
        try
        {
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[0])));
            if (!doc.RootElement.TryGetProperty("exp", out var expEl) || !expEl.TryGetInt64(out var exp))
                return Access.None;
            if (!doc.RootElement.TryGetProperty("role", out var roleEl))
                return Access.None;
            var role = roleEl.GetString() ?? "";
            if (role is not (AdminAreas.Admin or AdminAreas.Village or AdminAreas.Police))
                return Access.None;
            if (now.ToUnixTimeSeconds() >= exp)
                return Access.Expired;
            return new Access(AccessKind.Authorized, role, DateTimeOffset.FromUnixTimeSeconds(exp));
        }
        catch
        {
            return Access.None;
        }
    }

    public static List<SignInAccount> AccountsFromEnvironment() =>
    [
        Read("ADMIN_USERNAME", "ADMIN_PASSWORD", AdminAreas.Admin, "admin"),
        Read("VILLAGE_USERNAME", "VILLAGE_PASSWORD", AdminAreas.Village, ""),
        Read("POLICE_USERNAME", "POLICE_PASSWORD", AdminAreas.Police, ""),
    ];

    private static string ApiKey() => Environment.GetEnvironmentVariable("ADMIN_API_KEY") ?? "";

    private static string SessionSecret() => Environment.GetEnvironmentVariable("ADMIN_SESSION_SECRET") ?? "";

    private static SignInAccount Read(string userVar, string passVar, string role, string defaultUser)
    {
        var user = Environment.GetEnvironmentVariable(userVar);
        if (string.IsNullOrEmpty(user)) user = defaultUser;
        var pass = Environment.GetEnvironmentVariable(passVar) ?? "";
        return new SignInAccount(user, pass, role);
    }

    private static string Sign(string payload, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Base64Url(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }

    private static byte[] Sha(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private static bool FixedBytes(byte[] a, byte[] b) => CryptographicOperations.FixedTimeEquals(a, b);

    private static bool FixedEqual(string a, string b) => FixedBytes(Sha(a), Sha(b));
}
