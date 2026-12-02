using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker.Http;

namespace SaintLouisvilleApi.Services;

// Browser sign-in. Passwords stay in function app settings. The browser receives
// a signed token, not ADMIN_API_KEY. Scripts may still send that key in x-admin-key.
public static class AdminSession
{
    public const int SessionHours = 12;

    public static bool IsAuthorized(HttpRequestData req)
    {
        var secret = Secret();
        if (secret.Length == 0) return false;
        if (!req.Headers.TryGetValues("x-admin-key", out var values)) return false;
        var presented = values.FirstOrDefault() ?? "";
        if (presented.Length == 0) return false;
        if (FixedEqual(presented, secret)) return true;
        return TryReadRole(presented, secret, out _);
    }

    public static bool TryIssue(string username, string password, out string token, out string role, out DateTimeOffset expiresAt)
    {
        token = "";
        role = "";
        expiresAt = default;
        var secret = Secret();
        if (secret.Length == 0 || !PasswordsConfigured()) return false;
        if (!TryMatch(username, password, out role)) return false;
        expiresAt = DateTimeOffset.UtcNow.AddHours(SessionHours);
        token = Issue(role, secret, expiresAt);
        return true;
    }

    public static bool PasswordsConfigured()
    {
        foreach (var account in Accounts())
        {
            if (account.Password.Length > 0) return true;
        }
        return false;
    }

    private static string Secret() => Environment.GetEnvironmentVariable("ADMIN_API_KEY") ?? "";

    private static bool TryMatch(string username, string password, out string role)
    {
        role = "";
        var givenUser = Sha(username);
        var givenPass = Sha(password);
        var dummy = Sha("disabled-account");
        string? found = null;
        foreach (var account in Accounts())
        {
            var configured = account.Password.Length > 0 && account.Username.Length > 0;
            var userOk = FixedBytes(givenUser, configured ? Sha(account.Username) : dummy);
            var passOk = FixedBytes(givenPass, configured ? Sha(account.Password) : dummy);
            if (configured && userOk && passOk) found = account.Role;
        }
        if (found == null) return false;
        role = found;
        return true;
    }

    private static IEnumerable<(string Username, string Password, string Role)> Accounts()
    {
        yield return Read("ADMIN_USERNAME", "ADMIN_PASSWORD", "admin", "admin");
        yield return Read("VILLAGE_USERNAME", "VILLAGE_PASSWORD", "village", "");
        yield return Read("POLICE_USERNAME", "POLICE_PASSWORD", "police", "");
    }

    private static (string Username, string Password, string Role) Read(string userVar, string passVar, string role, string defaultUser)
    {
        var user = Environment.GetEnvironmentVariable(userVar);
        if (string.IsNullOrEmpty(user)) user = defaultUser;
        var pass = Environment.GetEnvironmentVariable(passVar) ?? "";
        return (user, pass, role);
    }

    private static string Issue(string role, string secret, DateTimeOffset expiresAt)
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["role"] = role,
            ["exp"] = expiresAt.ToUnixTimeSeconds(),
        });
        var body = Base64Url(Encoding.UTF8.GetBytes(payload));
        return body + "." + Sign(body, secret);
    }

    private static bool TryReadRole(string token, string secret, out string role)
    {
        role = "";
        var parts = token.Split('.');
        if (parts.Length != 2) return false;
        if (!FixedEqual(parts[1], Sign(parts[0], secret))) return false;
        try
        {
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[0])));
            var exp = doc.RootElement.GetProperty("exp").GetInt64();
            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp) return false;
            var value = doc.RootElement.GetProperty("role").GetString() ?? "";
            if (value is not ("admin" or "village" or "police")) return false;
            role = value;
            return true;
        }
        catch
        {
            return false;
        }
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
