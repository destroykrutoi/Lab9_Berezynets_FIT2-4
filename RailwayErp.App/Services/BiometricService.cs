using Microsoft.Extensions.Logging;
#if WINDOWS
using Windows.Security.Credentials.UI;
#endif

namespace RailwayErp.App.Services;

// Біометрична перевірка користувача засобами ОС.
// Windows — Windows Hello (відбиток пальця, обличчя або PIN Windows Hello);
// на Android це BiometricPrompt, на iOS — LocalAuthentication (Face ID / Touch ID).
public class BiometricService : IBiometricService
{
    private readonly ILogger<BiometricService> _logger;

    public BiometricService(ILogger<BiometricService> logger) => _logger = logger;

#if WINDOWS
    public async Task<BiometricStatus> GetStatusAsync()
    {
        var availability = await UserConsentVerifier.CheckAvailabilityAsync();
        return availability switch
        {
            UserConsentVerifierAvailability.Available => new(true, "Windows Hello готовий до використання"),
            UserConsentVerifierAvailability.DeviceNotPresent => new(false, "Windows Hello не налаштовано на цьому пристрої"),
            UserConsentVerifierAvailability.NotConfiguredForUser => new(false, "Windows Hello не налаштовано для користувача"),
            UserConsentVerifierAvailability.DisabledByPolicy => new(false, "Windows Hello вимкнено політикою"),
            _ => new(false, "Пристрій біометрії зайнятий")
        };
    }

    public async Task<bool> AuthenticateAsync(string reason)
    {
        // діалог Windows Hello прив'язується до вікна застосунку
        var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window;
        var hwnd = window is null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(window);

        var result = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(hwnd, reason);
        _logger.LogInformation("Біометрична перевірка Windows Hello: {Result}", result);
        return result == UserConsentVerificationResult.Verified;
    }
#else
    public Task<BiometricStatus> GetStatusAsync() =>
        Task.FromResult(new BiometricStatus(false, "Біометрія на цій платформі не підключена"));

    public Task<bool> AuthenticateAsync(string reason) => Task.FromResult(false);
#endif
}
