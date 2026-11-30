namespace RailwayErp.App.Services;

// Тема застосунку: ThemeMode ядра ↔ AppTheme MAUI, вибір зберігається в налаштуваннях
public class ThemeService : IThemeService
{
    private const string Key = "app_theme";
    private readonly IAppStateService _state;
    private readonly ISettingsService _settings;

    public ThemeService(IAppStateService state, ISettingsService settings)
    {
        _state = state;
        _settings = settings;
    }

    public ThemeMode CurrentTheme => (Application.Current?.UserAppTheme ?? AppTheme.Unspecified) switch
    {
        AppTheme.Light => ThemeMode.Light,
        AppTheme.Dark => ThemeMode.Dark,
        _ => ThemeMode.System
    };

    public void ApplySaved()
    {
        if (Enum.TryParse(_settings.Get(Key), out ThemeMode theme) && Application.Current is not null)
            Application.Current.UserAppTheme = ToMaui(theme);
    }

    public void SetTheme(ThemeMode theme)
    {
        if (Application.Current is null) return;
        // тема застосовується до всього застосунку, а отже — до всіх сторінок
        Application.Current.UserAppTheme = ToMaui(theme);
        _settings.Set(Key, theme.ToString());
        _state.Log($"Тему змінено на {theme}, вибір збережено в Preferences");
    }

    private static AppTheme ToMaui(ThemeMode theme) => theme switch
    {
        ThemeMode.Light => AppTheme.Light,
        ThemeMode.Dark => AppTheme.Dark,
        _ => AppTheme.Unspecified
    };
}
