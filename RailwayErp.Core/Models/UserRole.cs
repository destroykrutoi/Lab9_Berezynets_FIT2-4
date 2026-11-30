namespace RailwayErp.Core.Models;

// Ролі модуля «Склад запасних частин»
public enum UserRole
{
    Storekeeper,
    Administrator
}

public enum AuthMethod
{
    Password,
    Biometric
}

// Дані поточної сесії: хто увійшов, з якою роллю, яким способом і до коли дійсний токен
public record UserSession(string Login, string DisplayName, UserRole Role, DateTimeOffset ExpiresAt, AuthMethod Method);

// Відповідь сервера на POST /api/auth/login
public class TokenResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public string Role { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
}

// Відповідь сервера на GET /api/auth/me
public class UserProfile
{
    public string Login { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}

// Обліковий запис у списку «Керування користувачами»
public class UserAccountInfo
{
    public string Login { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public DateTime? LastLogin { get; set; }

    public string RoleText => RoleNames.ToText(Enum.TryParse<UserRole>(Role, out var r) ? r : null);
    public string LastLoginText => LastLogin is { } t ? $"Останній вхід: {t:dd.MM.yyyy HH:mm}" : "Ще не входив";
}

public static class RoleNames
{
    public static string ToText(UserRole? role) => role switch
    {
        UserRole.Administrator => "Адміністратор",
        UserRole.Storekeeper => "Комірник",
        _ => "—"
    };
}
