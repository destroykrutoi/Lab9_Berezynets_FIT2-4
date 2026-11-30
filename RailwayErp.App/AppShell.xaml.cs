using RailwayErp.App.Views;

namespace RailwayErp.App;

public partial class AppShell : Shell
{
    private readonly ISessionService _session;

    public AppShell(ISessionService session)
    {
        InitializeComponent();
        _session = session;
        Routing.RegisterRoute(Routes.PartDetail, typeof(PartDetailPage));
        Routing.RegisterRoute(Routes.PartEdit, typeof(PartEditPage));
        Routing.RegisterRoute(Routes.Movement, typeof(MovementEditPage));
        Routing.RegisterRoute(Routes.Inventory, typeof(InventoryPage));
        Routing.RegisterRoute(Routes.Users, typeof(UsersPage));
    }

    // захист навігації: без активної сесії будь-який перехід (зокрема deep link) повертає на екран входу
    protected override void OnNavigating(ShellNavigatingEventArgs args)
    {
        base.OnNavigating(args);
        if (CurrentItem is null || args.Target is null) return; // початкове відкриття Shell
        var target = args.Target.Location.OriginalString;
        if (!_session.IsAuthenticated && !target.Contains("login"))
        {
            args.Cancel();
            Dispatcher.Dispatch(async () => await GoToAsync(Routes.Login));
        }
    }
}
