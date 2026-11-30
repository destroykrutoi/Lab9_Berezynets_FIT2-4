using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace RailwayErp.App;

// Deep link railwayerp://part/{id} відкриває картку запчастини (Intent Filter)
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = DeepLinkService.Scheme, DataHost = "part")]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        HandleDeepLink(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        HandleDeepLink(intent);
    }

    private static void HandleDeepLink(Intent? intent)
    {
        if (intent?.Data?.ToString() is not { } text || !Uri.TryCreate(text, UriKind.Absolute, out var uri)) return;
        var service = IPlatformApplication.Current?.Services.GetService<IDeepLinkService>();
        if (service is null)
            DeepLinkService.PendingUri = uri; // застосунок ще не створено — обробимо після запуску
        else
            _ = service.HandleAsync(uri);    // до входу посилання буде відкладено сервісом
    }
}
