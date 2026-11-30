using Serilog.Events;

namespace RailwayErp.Core.Tests.ViewModels;

public class UsersViewModelTests
{
    [Fact]
    public async Task Load_AsStorekeeper_DeniedWithoutServerCall()
    {
        var api = new Mock<IAuthApi>();
        var vm = new UsersViewModel(TestData.SessionAs(UserRole.Storekeeper).Object, Mock.Of<IAuthService>(), api.Object,
            Mock.Of<INavigationService>(), NullLogger<UsersViewModel>.Instance);

        await vm.LoadCommand.ExecuteAsync(null);

        vm.Message.Should().Contain("Доступ заборонено");
        api.Verify(a => a.GetUsersAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Load_AsAdministrator_ShowsAccounts()
    {
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.GetTokenAsync()).ReturnsAsync("token");
        var api = new Mock<IAuthApi>();
        api.Setup(a => a.GetUsersAsync("token")).ReturnsAsync(new List<UserAccountInfo>
        {
            new() { Login = "berezynets.admin", Role = "Administrator" },
            new() { Login = "berezynets.storekeeper", Role = "Storekeeper" }
        });
        var nav = new Mock<INavigationService>();
        var vm = new UsersViewModel(TestData.SessionAs(UserRole.Administrator).Object, auth.Object, api.Object,
            nav.Object, NullLogger<UsersViewModel>.Instance);

        await vm.LoadCommand.ExecuteAsync(null);
        await vm.BackCommand.ExecuteAsync(null);

        vm.Users[1].RoleText.Should().Be("Комірник");
        nav.Verify(n => n.GoBackAsync(), Times.Once);
    }
}

public class SettingsViewModelTests
{
    private readonly Mock<IThemeService> _theme = new();
    private readonly Mock<INetworkService> _network = new();

    private SettingsViewModel CreateSut() =>
        new(_theme.Object, new AppStateService(NullLogger<AppStateService>.Instance), Mock.Of<IDiagnosticsService>(),
            TestData.SessionAs(UserRole.Storekeeper).Object, _network.Object, NullLogger<SettingsViewModel>.Instance);

    [Theory]
    [InlineData("Light", ThemeMode.Light)]
    [InlineData("Dark", ThemeMode.Dark)]
    public void SetTheme_SavesChoice(string parameter, ThemeMode mode)
    {
        CreateSut().SetThemeCommand.Execute(parameter);
        _theme.Verify(t => t.SetTheme(mode), Times.Once);
    }

    [Fact]
    public void OfflineSwitch_TurnsOnNetworkSimulation()
    {
        _network.SetupProperty(n => n.SimulateOffline);
        var vm = CreateSut();

        vm.IsOffline = true;

        _network.Object.SimulateOffline.Should().BeTrue();
    }

    [Fact]
    public void Refresh_ShowsRoleAndTheme()
    {
        _theme.Setup(t => t.CurrentTheme).Returns(ThemeMode.Light);
        var vm = CreateSut();

        vm.Refresh();

        vm.CurrentThemeText.Should().Be("Поточна тема: світла");
        vm.AccountInfo.Should().Contain("Комірник");
    }
}

public class LogViewModelTests
{
    [Fact]
    public async Task Refresh_ShowsFilteredRecords()
    {
        var reader = new Mock<ILogReaderService>();
        reader.Setup(r => r.CurrentFileName).Returns("app-20261201.log");
        reader.Setup(r => r.ReadLatestAsync(It.IsAny<int>(), It.IsAny<LogEventLevel>())).ReturnsAsync(new List<LogRecord>
        {
            new(DateTime.Now, LogEventLevel.Warning, "MovementRepository", "Видачу відхилено", "")
        });
        var diagnostics = new Mock<IDiagnosticsService>();
        diagnostics.Setup(d => d.SendBugReportAsync()).ReturnsAsync("Звіт збережено локально");
        var vm = new LogViewModel(reader.Object, diagnostics.Object);

        vm.SelectedLevelIndex = 3;
        await vm.ReportCommand.ExecuteAsync(null);

        vm.Entries.Should().ContainSingle().Which.LevelColorHex.Should().Be("#E65100");
        vm.ReportStatus.Should().Be("Звіт збережено локально");
    }
}

public class LoginViewModelExtraTests
{
    private readonly Mock<IAuthService> _auth = new();
    private readonly Mock<IBiometricService> _biometric = new();

    private LoginViewModel CreateSut()
    {
        _biometric.Setup(b => b.GetStatusAsync()).ReturnsAsync(new BiometricStatus(true, "доступна"));
        return new LoginViewModel(_auth.Object, _biometric.Object, Mock.Of<IServerConfig>(), Mock.Of<IDeepLinkService>(),
            Mock.Of<INavigationService>(), NullLogger<LoginViewModel>.Instance);
    }

    [Fact]
    public async Task WrongPassword_ShowsError()
    {
        _auth.Setup(a => a.LoginAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(new LoginResult(false, "Невірний логін або пароль"));
        var vm = CreateSut();
        vm.Login = "berezynets.storekeeper";
        vm.Password = "x";

        await vm.LoginCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be("Невірний логін або пароль");
    }

    [Fact]
    public async Task PinningFailure_ShowsSecurityMessage()
    {
        _auth.Setup(a => a.LoginAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new CertificatePinningException("pin", new HttpRequestException()));
        var vm = CreateSut();
        vm.Login = "berezynets.storekeeper";
        vm.Password = "x";

        await vm.LoginCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Contain("Небезпечне з'єднання");
    }

    [Fact]
    public async Task StoredToken_EnablesBiometricAndForgetRemovesIt()
    {
        _auth.Setup(a => a.HasStoredTokenAsync()).ReturnsAsync(true);
        _auth.Setup(a => a.StoredLogin).Returns("berezynets.admin");
        _biometric.Setup(b => b.AuthenticateAsync(It.IsAny<string>())).ReturnsAsync(false);
        var vm = CreateSut();
        await vm.InitializeCommand.ExecuteAsync(null);

        vm.IsBiometricPanelVisible.Should().BeTrue();
        await vm.BiometricLoginCommand.ExecuteAsync(null);
        vm.ErrorMessage.Should().Contain("Біометричну");

        await vm.ForgetCommand.ExecuteAsync(null);
        _auth.Verify(a => a.Logout(true), Times.Once);
    }
}
