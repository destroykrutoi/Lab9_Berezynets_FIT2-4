using Microsoft.Extensions.Logging;
using RailwayErp.Core.Models;

namespace RailwayErp.Core.Services;

public interface ISessionService
{
    UserSession? Current { get; }
    UserRole? CurrentRole { get; }
    bool IsAuthenticated { get; }
    bool IsInRole(UserRole role);
    void Start(UserSession session);
    void End();
    event EventHandler? SessionChanged;
}

// Стан сесії після входу. Singleton — одна сесія на весь час роботи застосунку,
// її бачать усі ViewModel і сервіси.
public class SessionService : ISessionService
{
    private readonly ILogger<SessionService> _logger;

    public SessionService(ILogger<SessionService> logger) => _logger = logger;

    public UserSession? Current { get; private set; }

    public UserRole? CurrentRole => Current?.Role;

    // сесія вважається активною, лише поки не минув термін дії токена
    public bool IsAuthenticated => Current is not null && Current.ExpiresAt > DateTimeOffset.UtcNow;

    public bool IsInRole(UserRole role) => IsAuthenticated && Current!.Role == role;

    public event EventHandler? SessionChanged;

    public void Start(UserSession session)
    {
        Current = session;
        _logger.LogInformation("Сесію розпочато: {Login}, роль {Role}, вхід через {Method}, токен дійсний до {ExpiresAt:HH:mm}",
            session.Login, session.Role, session.Method, session.ExpiresAt.ToLocalTime());
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void End()
    {
        if (Current is null) return;
        _logger.LogInformation("Сесію завершено: {Login}", Current.Login);
        Current = null;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }
}
