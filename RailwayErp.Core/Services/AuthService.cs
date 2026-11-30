using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RailwayErp.Core.Models;

namespace RailwayErp.Core.Services;

public record LoginResult(bool Success, string Message);

public interface IAuthService
{
    Task<LoginResult> LoginAsync(string login, string password);
    Task<LoginResult> RestoreSessionAsync();
    Task<string?> GetTokenAsync();
    Task<bool> HasStoredTokenAsync();
    string? StoredLogin { get; }
    void Logout(bool forgetToken);
}

// Вхід за логіном і паролем; токен доступу зберігається лише в SecureStorage
// (на Windows — зашифрований DPAPI файл користувача, на Android — Keystore, на iOS — Keychain)
public class AuthService : IAuthService
{
    private const string TokenKey = "auth_token";
    private const string LoginKey = "auth_last_login"; // не секрет: лише для підказки на екрані входу

    private readonly IAuthApi _api;
    private readonly ISessionService _session;
    private readonly ISecureStoreService _secure;
    private readonly ISettingsService _settings;
    private readonly ILogger<AuthService> _logger;

    public AuthService(IAuthApi api, ISessionService session, ISecureStoreService secure, ISettingsService settings,
        ILogger<AuthService> logger)
    {
        _api = api;
        _session = session;
        _secure = secure;
        _settings = settings;
        _logger = logger;
    }

    public string? StoredLogin => _settings.Get(LoginKey);

    public async Task<LoginResult> LoginAsync(string login, string password)
    {
        var token = await _api.AuthenticateAsync(login, password);
        if (token is null)
        {
            _logger.LogWarning("Невдала спроба входу для {Login}", login);
            return new LoginResult(false, "Невірний логін або пароль");
        }

        await _secure.SetAsync(TokenKey, token.AccessToken);
        _settings.Set(LoginKey, login);

        // роль і термін дії беруться з claims токена, а не з поля відповіді
        var claims = JwtClaims.Parse(token.AccessToken);
        _session.Start(new UserSession(claims.Login, claims.DisplayName, claims.Role, claims.ExpiresAt, AuthMethod.Password));
        return new LoginResult(true, $"Вхід виконано: {RoleNames.ToText(claims.Role)}");
    }

    // Повторний вхід за збереженим токеном (викликається після успішної біометричної перевірки)
    public async Task<LoginResult> RestoreSessionAsync()
    {
        var token = await GetTokenAsync();
        if (string.IsNullOrEmpty(token))
            return new LoginResult(false, "Немає збереженого входу — увійдіть за паролем");

        var claims = JwtClaims.Parse(token);
        if (claims.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            Logout(forgetToken: true);
            return new LoginResult(false, "Термін дії збереженого входу минув — увійдіть за паролем");
        }

        // сервер підтверджує, що токен дійсний, і повертає актуальну роль
        var profile = await _api.GetProfileAsync(token);
        if (profile is null || !Enum.TryParse<UserRole>(profile.Role, out var role))
        {
            Logout(forgetToken: true);
            return new LoginResult(false, "Сервер не прийняв збережений вхід — увійдіть за паролем");
        }

        _session.Start(new UserSession(profile.Login, profile.DisplayName, role, claims.ExpiresAt, AuthMethod.Biometric));
        return new LoginResult(true, $"Вхід через біометрію виконано: {RoleNames.ToText(role)}");
    }

    public Task<string?> GetTokenAsync() => _secure.GetAsync(TokenKey);

    public async Task<bool> HasStoredTokenAsync() => !string.IsNullOrEmpty(await GetTokenAsync());

    public void Logout(bool forgetToken)
    {
        _session.End();
        if (forgetToken)
        {
            _secure.Remove(TokenKey);
            _settings.Remove(LoginKey);
            _logger.LogInformation("Збережений токен видалено з SecureStorage");
        }
    }
}

// Читання claims із корисного навантаження JWT (підпис перевіряє сервер)
public record JwtClaims(string Login, string DisplayName, UserRole Role, DateTimeOffset ExpiresAt)
{
    public static JwtClaims Parse(string token)
    {
        var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        var root = doc.RootElement;
        return new JwtClaims(
            root.GetProperty("sub").GetString()!,
            root.GetProperty("name").GetString()!,
            Enum.Parse<UserRole>(root.GetProperty("role").GetString()!),
            DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("exp").GetInt64()));
    }
}
