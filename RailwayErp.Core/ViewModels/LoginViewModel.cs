using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RailwayErp.Core.Services;

namespace RailwayErp.Core.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly IBiometricService _biometric;
    private readonly IServerConfig _server;
    private readonly IDeepLinkService _deepLinks;
    private readonly INavigationService _navigation;
    private readonly ILogger<LoginViewModel> _logger;

    public LoginViewModel(IAuthService auth, IBiometricService biometric, IServerConfig server,
        IDeepLinkService deepLinks, INavigationService navigation, ILogger<LoginViewModel> logger)
    {
        _auth = auth;
        _biometric = biometric;
        _server = server;
        _deepLinks = deepLinks;
        _navigation = navigation;
        _logger = logger;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private string _login = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private string _password = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand), nameof(BiometricLoginCommand))]
    private bool _isBusy;

    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _biometricText = string.Empty;
    [ObservableProperty] private string _storedLoginText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BiometricLoginCommand))]
    [NotifyPropertyChangedFor(nameof(IsBiometricPanelVisible))]
    private bool _hasStoredToken;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BiometricLoginCommand))]
    private bool _isBiometricAvailable;

    // кнопка входу через біометрію показується лише користувачу, який уже має збережений токен
    public bool IsBiometricPanelVisible => HasStoredToken;

    // повідомлення про попередню помилку зникає, щойно користувач почав виправляти дані
    partial void OnLoginChanged(string value) => ErrorMessage = string.Empty;
    partial void OnPasswordChanged(string value)
    {
        if (!string.IsNullOrEmpty(value)) ErrorMessage = string.Empty;
    }

    public bool UseMitmServer
    {
        get => _server.UseMitmServer;
        set
        {
            if (_server.UseMitmServer == value) return;
            _server.UseMitmServer = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ServerText));
        }
    }

    public string ServerText => $"Сервер: {_server.BaseUrl}";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        HasStoredToken = await _auth.HasStoredTokenAsync();
        StoredLoginText = HasStoredToken ? $"Збережений вхід: {_auth.StoredLogin}" : string.Empty;
        if (string.IsNullOrEmpty(Login) && _auth.StoredLogin is { } last) Login = last;

        var status = await _biometric.GetStatusAsync();
        IsBiometricAvailable = status.IsAvailable;
        BiometricText = status.Description;
        Password = string.Empty;
        if (!IsBusy) StatusMessage = string.Empty;
    }

    private bool CanLogin() => !IsBusy && !string.IsNullOrWhiteSpace(Login) && !string.IsNullOrEmpty(Password);

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private Task LoginAsync() => RunAsync(() => _auth.LoginAsync(Login.Trim(), Password));

    private bool CanUseBiometric() => !IsBusy && HasStoredToken && IsBiometricAvailable;

    [RelayCommand(CanExecute = nameof(CanUseBiometric))]
    private Task BiometricLoginAsync() => RunAsync(async () =>
    {
        // біометрія не замінює пароль, а лише розблоковує доступ до вже збереженого токена
        if (!await _biometric.AuthenticateAsync("Підтвердіть вхід до складу RailwayErp"))
            return new LoginResult(false, "Біометричну перевірку не пройдено");
        return await _auth.RestoreSessionAsync();
    });

    [RelayCommand]
    private async Task ForgetAsync()
    {
        _auth.Logout(forgetToken: true);
        Login = string.Empty;
        await InitializeAsync();
        StatusMessage = "Збережений вхід видалено з пристрою";
    }

    private async Task RunAsync(Func<Task<LoginResult>> action)
    {
        IsBusy = true;
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        try
        {
            var result = await action();
            if (!result.Success)
            {
                ErrorMessage = result.Message;
                await InitializeAsync();
                return;
            }
            StatusMessage = result.Message;
            Password = string.Empty;
            await _navigation.GoToAsync(Routes.Parts);
            await _deepLinks.HandlePendingAsync();
        }
        catch (CertificatePinningException ex)
        {
            _logger.LogError(ex, "Вхід скасовано: сертифікат сервера не пройшов перевірку");
            ErrorMessage = "Небезпечне з'єднання: сертифікат сервера не збігається з очікуваним. " +
                           "Запит не надіслано, логін і пароль не передано.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogError(ex, "Сервер автентифікації недоступний");
            ErrorMessage = "Сервер автентифікації недоступний. Перевірте з'єднання.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
