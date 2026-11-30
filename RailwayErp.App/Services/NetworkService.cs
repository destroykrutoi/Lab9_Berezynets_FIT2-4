namespace RailwayErp.App.Services;

// Стан мережі: IConnectivity з DI + перемикач для імітації офлайн-режиму
public class NetworkService : INetworkService
{
    private readonly IConnectivity _connectivity;
    private readonly IAppStateService _state;
    private bool _simulateOffline;
    private bool _lastOnline;

    public NetworkService(IConnectivity connectivity, IAppStateService state)
    {
        _connectivity = connectivity;
        _state = state;
        _lastOnline = IsOnline;
        _connectivity.ConnectivityChanged += (_, _) => Raise();
    }

    public bool IsOnline =>
        !_simulateOffline && _connectivity.NetworkAccess == NetworkAccess.Internet;

    // тип з'єднання для індикатора: Wi-Fi, мобільна мережа, Ethernet
    public string ConnectionText
    {
        get
        {
            if (_simulateOffline) return "Мережа: офлайн (імітація)";
            if (_connectivity.NetworkAccess != NetworkAccess.Internet) return "Мережа: офлайн";
            var profiles = _connectivity.ConnectionProfiles.Select(p => p switch
            {
                ConnectionProfile.WiFi => "Wi-Fi",
                ConnectionProfile.Cellular => "мобільна мережа",
                ConnectionProfile.Ethernet => "Ethernet",
                ConnectionProfile.Bluetooth => "Bluetooth",
                _ => "інше"
            }).Distinct().ToList();
            return profiles.Count > 0 ? $"Мережа: онлайн ({string.Join(", ", profiles)})" : "Мережа: онлайн";
        }
    }

    public bool SimulateOffline
    {
        get => _simulateOffline;
        set
        {
            if (_simulateOffline == value) return;
            _simulateOffline = value;
            Raise();
        }
    }

    public event EventHandler<bool>? StatusChanged;

    private void Raise()
    {
        var online = IsOnline;
        if (online == _lastOnline) return;
        _lastOnline = online;
        _state.Log(online ? "Мережа: з'єднання з'явилося" : "Мережа: офлайн");
        StatusChanged?.Invoke(this, online);
    }
}
