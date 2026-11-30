namespace RailwayErp.Core.Services;

public interface IDeepLinkService
{
    Task<bool> HandleAsync(Uri uri);
    Task HandlePendingAsync();
}

// Обробка посилань виду railwayerp://part/{id}
public class DeepLinkService : IDeepLinkService
{
    public const string Scheme = "railwayerp";

    // посилання, отримане платформою до створення Shell
    public static Uri? PendingUri { get; set; }

    private readonly IAppStateService _state;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;

    public DeepLinkService(IAppStateService state, ISessionService session, INavigationService navigation)
    {
        _state = state;
        _session = session;
        _navigation = navigation;
    }

    public async Task HandlePendingAsync()
    {
        if (PendingUri is null) return;
        var uri = PendingUri;
        PendingUri = null;
        await HandleAsync(uri);
    }

    public async Task<bool> HandleAsync(Uri uri)
    {
        _state.Log($"Отримано deep link: {uri}");

        if (!uri.Scheme.Equals(Scheme, StringComparison.OrdinalIgnoreCase))
            return false;

        // посилання не відкриває дані в обхід входу: обробляється після автентифікації
        if (!_session.IsAuthenticated)
        {
            PendingUri = uri;
            _state.Log("Deep link відкладено до входу користувача");
            return false;
        }

        // для railwayerp://part/3 Host = "part", шлях = "/3" — картка запчастини
        var segment = uri.AbsolutePath.Trim('/');
        if (uri.Host.Equals("part", StringComparison.OrdinalIgnoreCase) && int.TryParse(segment, out var id))
        {
            await _navigation.GoToAsync($"//parts/partdetail?id={id}");
            _state.Log($"Deep link: відкрито картку запчастини Id = {id}");
            return true;
        }

        _state.Log("Deep link не розпізнано");
        return false;
    }
}
