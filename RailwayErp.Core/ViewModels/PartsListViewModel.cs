using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.ViewModels;

// Список запчастин: пошук і фільтри, індикатор мережі, струшування — швидка інвентаризація
public partial class PartsListViewModel : ObservableObject, IQueryReceiver
{
    private readonly ISparePartRepository _parts;
    private readonly ISyncQueue _queue;
    private readonly ISyncService _sync;
    private readonly INetworkService _network;
    private readonly ISessionService _session;
    private readonly IAuthService _auth;
    private readonly IShakeDetector _shake;
    private readonly INavigationService _navigation;
    private readonly IDialogService _dialog;
    private readonly IMainThreadDispatcher _mainThread;
    private readonly ILogger<PartsListViewModel> _logger;

    public PartsListViewModel(ISparePartRepository parts, ISyncQueue queue, ISyncService sync, INetworkService network,
        ISessionService session, IAuthService auth, IShakeDetector shake, INavigationService navigation,
        IDialogService dialog, IMainThreadDispatcher mainThread, ILogger<PartsListViewModel> logger)
    {
        _parts = parts;
        _queue = queue;
        _sync = sync;
        _network = network;
        _session = session;
        _auth = auth;
        _shake = shake;
        _navigation = navigation;
        _dialog = dialog;
        _mainThread = mainThread;
        _logger = logger;

        // зміни, зроблені на інших сторінках (картка, форма, інвентаризація), оновлюють список
        _parts.Changed += (_, _) => _mainThread.BeginInvoke(async () => await SafeLoadAsync());
        _queue.QueueChanged += (_, _) => _mainThread.BeginInvoke(async () => await UpdateQueueAsync());
        _network.StatusChanged += (_, online) => _mainThread.BeginInvoke(() =>
        {
            UpdateNetwork();
            SyncMessage = online ? "З'єднання відновлено — синхронізація черги" : "Офлайн: зміни зберігаються локально";
        });
        _session.SessionChanged += (_, _) => _mainThread.BeginInvoke(UpdateSession);
        UpdateNetwork();
    }

    public ObservableCollection<SparePart> Parts { get; } = new();

    public IReadOnlyList<string> Categories { get; } = new[] { PartCategories.All }.Concat(PartCategories.Items).ToList();

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _selectedCategory = PartCategories.All;
    [ObservableProperty] private bool _onlyLow;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _summary = string.Empty;
    [ObservableProperty] private string _networkText = string.Empty;
    [ObservableProperty] private bool _isOnline;
    [ObservableProperty] private int _queueCount;
    [ObservableProperty] private string _syncMessage = string.Empty;
    [ObservableProperty] private string _shakeText = string.Empty;

    partial void OnSearchTextChanged(string value) => LoadCommand.Execute(null);
    partial void OnSelectedCategoryChanged(string value) => LoadCommand.Execute(null);
    partial void OnOnlyLowChanged(bool value) => LoadCommand.Execute(null);

    // дії адміністратора: створення позицій, керування користувачами
    public bool IsAdmin => _session.IsInRole(UserRole.Administrator);
    public string UserText => _session.Current is { } s ? $"{s.DisplayName} ({s.Login})" : "Вхід не виконано";
    public string RoleText => $"Роль: {RoleNames.ToText(_session.CurrentRole)}";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        // результат форми, повернений у список
        if (query.TryGetValue("SavedPartId", out var id))
            SyncMessage = $"Збережено запчастину Id = {id}";
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var list = await _parts.SearchAsync(SearchText, SelectedCategory, OnlyLow);
            Parts.Clear();
            foreach (var p in list) Parts.Add(p);
            IsEmpty = Parts.Count == 0;
            Summary = $"Позицій: {Parts.Count}, нижче мінімуму: {Parts.Count(p => p.Status != StockStatus.Normal)}";
            await UpdateQueueAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка завантаження списку запчастин");
            SyncMessage = "Не вдалося завантажити склад — деталі в журналі";
        }
    }

    private async Task SafeLoadAsync()
    {
        try { await LoadAsync(); }
        catch (Exception ex) { _logger.LogError(ex, "Помилка оновлення списку"); }
    }

    [RelayCommand]
    private Task OpenAsync(SparePart? part) =>
        part is null ? Task.CompletedTask
            : _navigation.GoToAsync(Routes.PartDetail, new Dictionary<string, object> { ["Part"] = part });

    [RelayCommand]
    private async Task AddAsync()
    {
        if (!_session.IsInRole(UserRole.Administrator))
        {
            _logger.LogWarning("Відмова в доступі: {Login} намагався створити позицію складу", _session.Current?.Login);
            await _dialog.AlertAsync("Доступ заборонено", "Створювати нові позиції складу може лише адміністратор");
            return;
        }
        await _navigation.GoToAsync(Routes.PartEdit);
    }

    [RelayCommand]
    private Task InventoryAsync() => _navigation.GoToAsync(Routes.Inventory);

    [RelayCommand]
    private async Task OpenUsersAsync()
    {
        if (!_session.IsInRole(UserRole.Administrator))
        {
            await _dialog.AlertAsync("Доступ заборонено", "Керування користувачами доступне лише адміністратору");
            return;
        }
        await _navigation.GoToAsync(Routes.Users);
    }

    [RelayCommand]
    private async Task SyncAsync()
    {
        SyncMessage = (await _sync.SyncAsync()).Message;
        await UpdateQueueAsync();
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        _auth.Logout(forgetToken: false);
        Parts.Clear();
        SyncMessage = string.Empty;
        await _navigation.GoToAsync(Routes.Login);
    }

    // акселерометр працює лише поки список на екрані (OnAppearing / OnDisappearing)
    public void StartSensors()
    {
        if (!_shake.IsSupported)
        {
            ShakeText = "Акселерометр недоступний — інвентаризація через кнопку";
            return;
        }
        _shake.Shaken += OnShaken;
        _shake.Start();
        ShakeText = "Струсніть пристрій — швидка інвентаризація";
    }

    public void StopSensors()
    {
        _shake.Shaken -= OnShaken;
        _shake.Stop();
    }

    private void OnShaken(object? sender, EventArgs e) =>
        _mainThread.BeginInvoke(async () =>
        {
            StopSensors();
            _logger.LogInformation("Струшування: відкрито швидку інвентаризацію");
            await _navigation.GoToAsync(Routes.Inventory);
        });

    private async Task UpdateQueueAsync() => QueueCount = (await _queue.GetPendingAsync()).Count;

    private void UpdateNetwork()
    {
        IsOnline = _network.IsOnline;
        NetworkText = _network.ConnectionText;
    }

    public void UpdateSession()
    {
        OnPropertyChanged(nameof(IsAdmin));
        OnPropertyChanged(nameof(UserText));
        OnPropertyChanged(nameof(RoleText));
    }
}
