using RailwayErp.App.Services;
using RailwayErp.App.Views;

namespace RailwayErp.App;

public partial class AppShell : Shell
{
    private readonly ISessionService _session;

    public AppShell(ISessionService session)
    {
        InitializeComponent();
        _session = session;
        Routing.RegisterRoute("routeedit", typeof(RouteEditPage));
        Routing.RegisterRoute("users", typeof(UsersPage));
        Routing.RegisterRoute("inspectionedit", typeof(InspectionEditPage));
        Routing.RegisterRoute("inspectiondetail", typeof(InspectionDetailPage));
        Routing.RegisterRoute("inspectionmap", typeof(InspectionMapPage));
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
            Dispatcher.Dispatch(async () => await GoToAsync("//login"));
        }
    }
}
