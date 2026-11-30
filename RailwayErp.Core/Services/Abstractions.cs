namespace RailwayErp.Core.Services;

// Інтерфейси ядра над платформними API MAUI.
// Реалізації — у проєкті RailwayErp.App, у тестах замість них підставляються mock-об'єкти.

// Навігація (Shell.Current.GoToAsync)
public interface INavigationService
{
    Task GoToAsync(string route, IDictionary<string, object>? parameters = null);
    Task GoBackAsync();
}

// Діалоги (DisplayAlert)
public interface IDialogService
{
    Task AlertAsync(string title, string message);
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);
}

// Звичайні налаштування (Preferences) — лише несекретні значення
public interface ISettingsService
{
    string? Get(string key);
    void Set(string key, string value);
    void Remove(string key);
}

// Захищене сховище (SecureStorage)
public interface ISecureStoreService
{
    Task<string?> GetAsync(string key);
    Task SetAsync(string key, string value);
    bool Remove(string key);
}

// Виконання коду в UI-потоці (MainThread)
public interface IMainThreadDispatcher
{
    void BeginInvoke(Action action);
}

// Каталоги застосунку (FileSystem.AppDataDirectory)
public interface IAppPaths
{
    string DataDirectory { get; }
}

// Отримувач параметрів навігації (аналог IQueryAttributable з MAUI, без залежності від Microsoft.Maui)
public interface IQueryReceiver
{
    void ApplyQueryAttributes(IDictionary<string, object> query);
}

// ---------------------------------------------------------------------------------------------
// Апаратні можливості пристрою (лабораторна робота № 7)
// ---------------------------------------------------------------------------------------------
public enum DevicePermission
{
    Camera,
    LocationWhenInUse
}

public interface IPermissionService
{
    // true — дозвіл надано; rationale — пояснення, навіщо він потрібен
    Task<bool> EnsureAsync(DevicePermission permission, string rationale);
    void OpenAppSettings();
}

public record PhotoResult(string? Path, string? Error, bool Cancelled = false)
{
    public bool Success => Path is not null;
}

public interface IPhotoService
{
    bool IsCaptureSupported { get; }
    Task<PhotoResult> CaptureAsync(string fileTag);
    Task<PhotoResult> PickAsync(string fileTag);
}

public record GeoPoint(double Latitude, double Longitude, double? Accuracy);

public record LocationResult(GeoPoint? Location, string? Error)
{
    public bool Success => Location is not null;
}

public interface IDeviceLocationService
{
    Task<LocationResult> GetCurrentAsync(CancellationToken ct = default);
}

public interface IShakeDetector
{
    bool IsSupported { get; }
    bool IsMonitoring { get; }
    event EventHandler? Shaken;
    void Start();
    void Stop();
}

public interface IMapLauncher
{
    Task<bool> OpenAsync(double latitude, double longitude, string name);
}

public interface INetworkService
{
    bool IsOnline { get; }
    bool SimulateOffline { get; set; }
    string ConnectionText { get; }
    event EventHandler<bool>? StatusChanged;
}

// ---------------------------------------------------------------------------------------------
// Тема, біометрія, діагностика
// ---------------------------------------------------------------------------------------------
public enum ThemeMode
{
    System,
    Light,
    Dark
}

public interface IThemeService
{
    ThemeMode CurrentTheme { get; }
    void ApplySaved();
    void SetTheme(ThemeMode theme);
}

public record BiometricStatus(bool IsAvailable, string Description);

public interface IBiometricService
{
    Task<BiometricStatus> GetStatusAsync();
    Task<bool> AuthenticateAsync(string reason);
}

public interface IDiagnosticsService
{
    bool IsCrashReportingEnabled { get; }
    string CrashReportingText { get; }
    void TrackEvent(string name, IDictionary<string, string>? properties = null);
    Task<string> SendBugReportAsync();
}
