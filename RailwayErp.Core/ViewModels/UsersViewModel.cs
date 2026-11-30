using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RailwayErp.Core.Models;
using RailwayErp.Core.Services;

namespace RailwayErp.Core.ViewModels;

// Екран «Керування користувачами» — доступний лише ролі «Адміністратор»
public partial class UsersViewModel : ObservableObject
{
    private readonly ISessionService _session;
    private readonly IAuthService _auth;
    private readonly IAuthApi _api;
    private readonly INavigationService _navigation;
    private readonly ILogger<UsersViewModel> _logger;

    public UsersViewModel(ISessionService session, IAuthService auth, IAuthApi api, INavigationService navigation, ILogger<UsersViewModel> logger)
    {
        _session = session;
        _auth = auth;
        _api = api;
        _navigation = navigation;
        _logger = logger;
    }

    public ObservableCollection<UserAccountInfo> Users { get; } = new();

    [ObservableProperty] private string _message = string.Empty;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Users.Clear();
        // навіть якщо на цей екран потрапили в обхід прихованої кнопки (наприклад, через маршрут) —
        // дані не завантажуються без ролі адміністратора
        if (!_session.IsInRole(UserRole.Administrator))
        {
            _logger.LogWarning("Відмова в доступі до керування користувачами: {Login}, роль {Role}",
                _session.Current?.Login, _session.CurrentRole);
            Message = "Доступ заборонено: розділ доступний лише адміністратору";
            return;
        }

        try
        {
            var token = await _auth.GetTokenAsync() ?? string.Empty;
            foreach (var user in await _api.GetUsersAsync(token))
                Users.Add(user);
            Message = $"Облікових записів: {Users.Count}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не вдалося завантажити список користувачів");
            Message = ex is AccessDeniedException ? ex.Message : "Не вдалося завантажити список користувачів";
        }
    }

    [RelayCommand]
    private Task BackAsync() => _navigation.GoBackAsync();
}
