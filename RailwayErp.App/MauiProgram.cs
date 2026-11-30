using Microsoft.Extensions.Logging;
using RailwayErp.Core.Repositories;
using RailwayErp.App.Services;
using RailwayErp.Core.ViewModels;
using RailwayErp.App.Views;
using Serilog;

namespace RailwayErp.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // журнал і глобальні обробники — до створення застосунку, щоб не пропустити ранні помилки
        Log.Logger = LoggingSetup.CreateLogger();
        LoggingSetup.RegisterGlobalExceptionHandlers();

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Logging.ClearProviders();
        builder.Logging.AddSerilog(Log.Logger, dispose: true);
#if DEBUG
        builder.Logging.AddDebug();
#endif

        // сервіс автоматичного збору крашів (Sentry)
        if (SentryConfig.IsConfigured)
        {
            builder.UseSentry(options =>
            {
                options.Dsn = SentryConfig.Dsn;
                options.Release = SentryConfig.Release;
#if DEBUG
                options.Environment = "debug";
#else
                options.Environment = "production";
#endif
                options.SendDefaultPii = false;           // без IP-адреси та імені користувача ОС
                options.ServerName = "railwayerp-client"; // замість імені комп'ютера
                options.AttachStacktrace = true;
                options.MinimumBreadcrumbLevel = LogLevel.Information;
                options.MinimumEventLevel = LogLevel.Error;
                options.IncludeTextInBreadcrumbs = false; // тексти полів введення не надсилаються
            });
        }

        // реалізації інтерфейсів ядра над API MAUI (лабораторна робота № 8)
        builder.Services.AddSingleton<INavigationService, ShellNavigationService>();
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<ISettingsService, SettingsService>();
        builder.Services.AddSingleton<ISecureStoreService, SecureStoreService>();
        builder.Services.AddSingleton<IMainThreadDispatcher, MainThreadDispatcher>();
        builder.Services.AddSingleton<IAppPaths, AppPaths>();

        // стан застосунку, тема, deep link (з лабораторної роботи № 3)
        builder.Services.AddSingleton<IAppStateService, AppStateService>();
        builder.Services.AddSingleton<IThemeService, ThemeService>();
        builder.Services.AddSingleton<IDeepLinkService, DeepLinkService>();

        // автентифікація, ролі та захищене з'єднання (лабораторна робота № 6)
        builder.Services.AddSingleton<ISessionService, SessionService>();
        builder.Services.AddSingleton<IServerConfig, ServerConfig>();
        builder.Services.AddSingleton<IPinnedHttpClientFactory, PinnedHttpClientFactory>();
        builder.Services.AddSingleton<IAuthApi, AuthApiClient>();
        builder.Services.AddSingleton<IAuthService, AuthService>();
        builder.Services.AddSingleton<IBiometricService, BiometricService>();
        builder.Services.AddSingleton<AppShell>();

        // локальна БД, репозиторій, шифрування, черга та синхронізація (з лабораторної роботи № 4)
        builder.Services.AddSingleton<AppDatabase>();
        builder.Services.AddSingleton<ICryptoService, AesCryptoService>();
        builder.Services.AddSingleton<ISyncQueue, SyncQueue>();
        builder.Services.AddSingleton<INetworkService, NetworkService>();
        builder.Services.AddSingleton<ISyncService, SyncService>();
        builder.Services.AddSingleton<ITrainRouteRepository, TrainRouteRepository>();

        // апаратні можливості пристрою (лабораторна робота № 7): API MAUI Essentials через інтерфейси
        builder.Services.AddSingleton<IMediaPicker>(MediaPicker.Default);
        builder.Services.AddSingleton<IGeolocation>(Geolocation.Default);
        builder.Services.AddSingleton<IAccelerometer>(Accelerometer.Default);
        builder.Services.AddSingleton<IConnectivity>(Connectivity.Current);
        builder.Services.AddSingleton<IMap>(Microsoft.Maui.ApplicationModel.Map.Default);
        builder.Services.AddSingleton<IPermissionService, PermissionService>();
        builder.Services.AddSingleton<IPhotoService, PhotoService>();
        builder.Services.AddSingleton<IDeviceLocationService, DeviceLocationService>();
        builder.Services.AddSingleton<IShakeDetector, ShakeDetector>();
        builder.Services.AddSingleton<IMapLauncher, MapLauncher>();
        builder.Services.AddSingleton<IInspectionRepository, InspectionRepository>();

        // журнал, аналітика, звіти про помилки
        builder.Services.AddSingleton<ILogReaderService, LogReaderService>();
        builder.Services.AddSingleton<IDiagnosticsService, DiagnosticsService>();

        builder.Services.AddTransient<TrainRouteListViewModel>();
        builder.Services.AddTransient<RouteEditViewModel>();
        builder.Services.AddTransient<DatabaseViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<LogViewModel>();
        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<UsersViewModel>();
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<UsersPage>();
        builder.Services.AddTransient<InspectionsViewModel>();
        builder.Services.AddTransient<InspectionEditViewModel>();
        builder.Services.AddTransient<InspectionDetailViewModel>();
        builder.Services.AddTransient<InspectionMapViewModel>();
        builder.Services.AddTransient<InspectionsPage>();
        builder.Services.AddTransient<InspectionEditPage>();
        builder.Services.AddTransient<InspectionDetailPage>();
        builder.Services.AddTransient<InspectionMapPage>();

        builder.Services.AddTransient<TrainRouteListPage>();
        builder.Services.AddTransient<RouteEditPage>();
        builder.Services.AddTransient<DatabasePage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<LogPage>();

        var app = builder.Build();
        Log.ForContext("SourceContext", "MauiProgram").Information(
            "Застосунок запущено: версія {Version}, {Platform} {OsVersion}, збір крашів: {CrashReporting}",
            AppInfo.VersionString, DeviceInfo.Platform, DeviceInfo.VersionString,
            SentryConfig.IsConfigured ? "Sentry" : "вимкнено");
        return app;
    }
}
