using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Authentication;
using RailwayErp.Core.Models;

namespace RailwayErp.Core.Services;

public interface IAuthApi
{
    Task<TokenResponse?> AuthenticateAsync(string login, string password);
    Task<UserProfile?> GetProfileAsync(string token);
    Task<List<UserAccountInfo>> GetUsersAsync(string token);
}

public class AccessDeniedException : Exception
{
    public AccessDeniedException(string message) : base(message) { }
}

// Мережеві запити автентифікації — лише через HttpClient із перевіркою сертифіката
public class AuthApiClient : IAuthApi
{
    private readonly IPinnedHttpClientFactory _factory;
    private readonly IServerConfig _config;

    public AuthApiClient(IPinnedHttpClientFactory factory, IServerConfig config)
    {
        _factory = factory;
        _config = config;
    }

    public Task<TokenResponse?> AuthenticateAsync(string login, string password) =>
        SendAsync(async http =>
        {
            using var response = await http.PostAsJsonAsync(_config.BaseUrl + "api/auth/login", new { login, password });
            if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<TokenResponse>();
        });

    public Task<UserProfile?> GetProfileAsync(string token) =>
        SendAsync(async http =>
        {
            using var response = await http.SendAsync(Authorized(HttpMethod.Get, "api/auth/me", token));
            if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<UserProfile>();
        });

    public Task<List<UserAccountInfo>> GetUsersAsync(string token) =>
        SendAsync(async http =>
        {
            using var response = await http.SendAsync(Authorized(HttpMethod.Get, "api/users", token));
            if (response.StatusCode == HttpStatusCode.Forbidden)
                throw new AccessDeniedException("Сервер відмовив у доступі: потрібна роль «Адміністратор»");
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<List<UserAccountInfo>>() ?? new();
        });

    private HttpRequestMessage Authorized(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, _config.BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    // відмова в рукостисканні TLS через невідповідність pin перетворюється на зрозумілий виняток
    private async Task<T> SendAsync<T>(Func<HttpClient, Task<T>> action)
    {
        try
        {
            return await action(_factory.Client);
        }
        catch (HttpRequestException ex) when (ex.InnerException is AuthenticationException && _factory.LastRejectedPin is { } pin)
        {
            throw new CertificatePinningException(pin, ex);
        }
    }
}
