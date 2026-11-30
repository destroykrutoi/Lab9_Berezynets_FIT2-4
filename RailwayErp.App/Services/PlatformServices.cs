namespace RailwayErp.App.Services;

// Реалізації інтерфейсів ядра над API MAUI. Реєструються в MauiProgram; у тестах — mock-об'єкти.

public class ShellNavigationService : INavigationService
{
    public Task GoToAsync(string route, IDictionary<string, object>? parameters = null) =>
        MainThread.InvokeOnMainThreadAsync(() =>
            parameters is null ? Shell.Current.GoToAsync(route) : Shell.Current.GoToAsync(route, parameters));

    public Task GoBackAsync() => MainThread.InvokeOnMainThreadAsync(() => Shell.Current.GoToAsync(".."));
}

public class DialogService : IDialogService
{
    public Task AlertAsync(string title, string message) =>
        MainThread.InvokeOnMainThreadAsync(() => Shell.Current.DisplayAlert(title, message, "OK"));

    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) =>
        MainThread.InvokeOnMainThreadAsync(() => Shell.Current.DisplayAlert(title, message, accept, cancel));
}

public class SettingsService : ISettingsService
{
    public string? Get(string key) => Preferences.Default.Get<string?>(key, null);
    public void Set(string key, string value) => Preferences.Default.Set(key, value);
    public void Remove(string key) => Preferences.Default.Remove(key);
}

public class SecureStoreService : ISecureStoreService
{
    public Task<string?> GetAsync(string key) => SecureStorage.Default.GetAsync(key);
    public Task SetAsync(string key, string value) => SecureStorage.Default.SetAsync(key, value);
    public bool Remove(string key) => SecureStorage.Default.Remove(key);
}

public class MainThreadDispatcher : IMainThreadDispatcher
{
    public void BeginInvoke(Action action) => MainThread.BeginInvokeOnMainThread(action);
}

public class AppPaths : IAppPaths
{
    public string DataDirectory => FileSystem.AppDataDirectory;
}
