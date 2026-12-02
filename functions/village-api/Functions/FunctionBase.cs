// Functions/FunctionBase.cs
using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using SaintLouisvilleApi.Services;

namespace SaintLouisvilleApi.Functions;

public abstract class FunctionBase
{
    protected readonly ILogger _logger;

    protected FunctionBase(ILogger logger)
    {
        _logger = logger;
    }

    protected readonly record struct SignedInUser(HttpResponseData? Error, string Role);

    protected async Task<SignedInUser> RequireUser(HttpRequestData req)
    {
        var access = AdminSession.AuthenticateRequest(req);
        if (access.Kind == AccessKind.Expired)
            return new SignedInUser(
                await ErrorJson(req, HttpStatusCode.Unauthorized, "Your session expired. Sign in again.", noStore: true, code: AdminSession.SessionExpiredCode),
                "");
        if (access.Kind != AccessKind.Authorized)
            return new SignedInUser(await ErrorJson(req, HttpStatusCode.Unauthorized, "Unauthorized", noStore: true), "");
        return new SignedInUser(null, access.Role);
    }

    protected async Task<HttpResponseData?> ForbidUnless(HttpRequestData req, string role, string area)
    {
        if (AdminAreas.CanWrite(role, area)) return null;
        return await ErrorJson(req, HttpStatusCode.Forbidden, "This account cannot change that.", noStore: true);
    }

    protected async Task<HttpResponseData?> RequireArea(HttpRequestData req, string area)
    {
        var user = await RequireUser(req);
        if (user.Error != null) return user.Error;
        return await ForbidUnless(req, user.Role, area);
    }

    protected async Task<T?> ReadBodyAsync<T>(HttpRequestData req)
    {
        try
        {
            var body = await new StreamReader(req.Body).ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(body)) return default;
            return JsonSerializer.Deserialize<T>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch
        {
            return default;
        }
    }

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    protected async Task<HttpResponseData> OkJson(HttpRequestData req, object data, bool noStore = false)
    {
        var res = req.CreateResponse(HttpStatusCode.OK);
        res.Headers.Add("Content-Type", "application/json");
        res.Headers.Add("Access-Control-Allow-Origin", "*");
        if (noStore) res.Headers.Add("Cache-Control", "no-store");
        await res.WriteStringAsync(JsonSerializer.Serialize(data, _jsonOptions));
        return res;
    }

    protected async Task<HttpResponseData> CreatedJson(HttpRequestData req, object data)
    {
        var res = req.CreateResponse(HttpStatusCode.Created);
        res.Headers.Add("Content-Type", "application/json");
        res.Headers.Add("Access-Control-Allow-Origin", "*");
        await res.WriteStringAsync(JsonSerializer.Serialize(data, _jsonOptions));
        return res;
    }

    protected async Task<HttpResponseData> ErrorJson(HttpRequestData req, HttpStatusCode status, string message, bool noStore = false, string? code = null)
    {
        var res = req.CreateResponse(status);
        res.Headers.Add("Content-Type", "application/json");
        res.Headers.Add("Access-Control-Allow-Origin", "*");
        if (noStore) res.Headers.Add("Cache-Control", "no-store");
        object body = code == null ? new { message } : new { message, code };
        await res.WriteStringAsync(JsonSerializer.Serialize(body, _jsonOptions));
        return res;
    }

    protected HttpResponseData Cors(HttpRequestData req)
    {
        var res = req.CreateResponse(HttpStatusCode.NoContent);
        res.Headers.Add("Access-Control-Allow-Origin", "*");
        res.Headers.Add("Access-Control-Allow-Methods", "GET,POST,PUT,DELETE,OPTIONS");
        res.Headers.Add("Access-Control-Allow-Headers", "Content-Type,x-admin-key");
        return res;
    }
}
