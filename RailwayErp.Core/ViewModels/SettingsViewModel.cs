using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RailwayErp.Core.Services;

namespace RailwayErp.Core.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeService _theme;
    private readonly IAppStateService _state;
    private readonly IDiagnosticsService _diagnostics;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly ISessionService _session;
    private readonly INetworkService _network;

    public SettingsViewModel(IThemeService theme, IAppStateService state, IDiagnosticsService diagnostics,
        ISessionService session, INetworkService network, ILogger<SettingsViewModel> logger)
    {
        _network = network;
        _theme = theme;
        _state = state;
        _diagnostics = diagnostics;
        _session = session;
        _logger = logger;
        UpdateText();
    }

    // імітація відсутності мережі: зміни накопичуються в SyncQueue і відправляються після появи з'єднання
    public bool IsOffline
    {
        get => _network.SimulateOffline;
        set
        {
            if (_network.SimulateOffline == value) return;
            _network.SimulateOffline = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NetworkText));
        }
    }

    public string NetworkText => _network.ConnectionText;

    public string AccountInfo => _session.Current is { } s
        ? $"Користувач: {s.Login}\nРоль: {Models.RoleNames.ToText(s.Role)}\n" +
          $"Спосіб входу: {(s.Method == Models.AuthMethod.Biometric ? "біометрія" : "логін і пароль")}\n" +
          $"Токен дійсний до {s.ExpiresAt.ToLocalTime():HH:mm dd.MM.yyyy}, зберігається в SecureStorage"
        : "Вхід не виконано";

    [ObservableProperty]
    private string _currentThemeText = string.Empty;

    [ObservableProperty]
    private string _diagnosticsMessage = string.Empty;

    public string SessionInfo =>
        $"Сесію розпочато о {_state.SessionStartedAt:HH:mm:ss}, повернень із фону: {_state.ResumeCount}";

    public string CrashReportingText => _diagnostics.CrashReportingText;


    [RelayCommand]
    private void SetTheme(string name)
    {
        if (Enum.TryParse(name, out ThemeMode theme))
        {
            _theme.SetTheme(theme);
            UpdateText();
        }
    }

    // Моделювання 1: виняток у фоновій задачі, результат якої ніхто не очікує
    [RelayCommand]
    private async Task SimulateTaskErrorAsync()
    {
        _logger.LogInformation("Моделювання: запуск фонової задачі, яка завершиться винятком");
        StartForgottenTask();

        // UnobservedTaskException виникає, коли збирач сміття фіналізує задачу з винятком
        await Task.Delay(500);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        DiagnosticsMessage = "Фонова задача завершилась винятком — запис ERR у журналі (вкладка «Логи»)";
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartForgottenTask() => Task.Run(RecalculateScheduleInBackground);

    private static void RecalculateScheduleInBackground() =>
        throw new InvalidOperationException("Змодельований збій: не вдалося перерахувати графік руху поїздів у фоновій задачі");

    // Моделювання 2: необроблений виняток у фоновому потоці — аварійне завершення застосунку
    [RelayCommand]
    private void SimulateCrash()
    {
        _logger.LogWarning("Моделювання: аварійне завершення через необроблений виняток у потоці TelemetryWorker");
        _diagnostics.TrackEvent("CrashSimulated");
        var thread = new Thread(ProcessTelemetry) { IsBackground = true, Name = "TelemetryWorker" };
        thread.Start();
    }

    private static void ProcessTelemetry() =>
        throw new InvalidOperationException("Змодельований краш: необроблений виняток під час обробки телеметрії поїзда");

    public void Refresh()
    {
        UpdateText();
        OnPropertyChanged(nameof(SessionInfo));
        OnPropertyChanged(nameof(CrashReportingText));
        OnPropertyChanged(nameof(AccountInfo));
        OnPropertyChanged(nameof(IsOffline));
        OnPropertyChanged(nameof(NetworkText));
    }

    private void UpdateText() =>
        CurrentThemeText = _theme.CurrentTheme switch
        {
            ThemeMode.Light => "Поточна тема: світла",
            ThemeMode.Dark => "Поточна тема: темна",
            _ => "Поточна тема: як у системі"
        };
}
