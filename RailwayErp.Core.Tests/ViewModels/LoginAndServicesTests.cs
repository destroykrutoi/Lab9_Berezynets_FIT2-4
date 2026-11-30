namespace RailwayErp.Core.Tests.ViewModels;

public class LoginViewModelTests
{
    [Fact]
    public async Task Login_Success_OpensWarehouse()
    {
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.LoginAsync("berezynets.storekeeper", "Store#2026")).ReturnsAsync(new LoginResult(true, "ok"));
        var biometric = new Mock<IBiometricService>();
        biometric.Setup(b => b.GetStatusAsync()).ReturnsAsync(new BiometricStatus(false, "—"));
        var nav = new Mock<INavigationService>();
        var vm = new LoginViewModel(auth.Object, biometric.Object, Mock.Of<IServerConfig>(), Mock.Of<IDeepLinkService>(),
            nav.Object, NullLogger<LoginViewModel>.Instance)
        {
            Login = "berezynets.storekeeper",
            Password = "Store#2026"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        nav.Verify(n => n.GoToAsync(Routes.Parts, null), Times.Once);
    }
}

public class AuthAndSessionTests
{
    [Fact]
    public async Task Login_StoresTokenInSecureStoreAndTakesRoleFromClaims()
    {
        var api = new Mock<IAuthApi>();
        var token = TestData.Jwt("berezynets.storekeeper", "Storekeeper", DateTimeOffset.UtcNow.AddHours(8));
        api.Setup(a => a.AuthenticateAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new TokenResponse { AccessToken = token });
        var session = new SessionService(NullLogger<SessionService>.Instance);
        var secure = new InMemorySecureStore();
        var settings = new InMemorySettings();

        await new AuthService(api.Object, session, secure, settings, NullLogger<AuthService>.Instance)
            .LoginAsync("berezynets.storekeeper", "Store#2026");

        secure.Values["auth_token"].Should().Be(token);
        settings.Values.Values.Should().NotContain(token);
        session.IsInRole(UserRole.Storekeeper).Should().BeTrue();
        session.IsInRole(UserRole.Administrator).Should().BeFalse();
    }

    [Fact]
    public async Task DeepLink_ToPart_AfterLogin_OpensCard()
    {
        var nav = new Mock<INavigationService>();
        var sut = new DeepLinkService(new AppStateService(NullLogger<AppStateService>.Instance),
            TestData.SessionAs(UserRole.Storekeeper).Object, nav.Object);

        (await sut.HandleAsync(new Uri("railwayerp://part/2"))).Should().BeTrue();

        nav.Verify(n => n.GoToAsync("//parts/partdetail?id=2", null), Times.Once);
    }

    [Fact]
    public void SyncRequest_MapsEntityTypesToApiResources()
    {
        var item = new SyncQueueItem { EntityType = nameof(StockIssue), EntityId = 4, Operation = "Insert", PayloadJson = "{}" };

        var request = SyncService.CreateRequest(item, "token");

        request.Method.Should().Be(HttpMethod.Post);
        request.RequestUri!.ToString().Should().EndWith("/api/issues");
        request.Headers.Authorization!.Parameter.Should().Be("token");
    }
}
