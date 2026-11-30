namespace RailwayErp.Core.Tests.ViewModels;

public class PartsListViewModelTests
{
    private readonly Mock<ISparePartRepository> _parts = new();
    private readonly Mock<ISyncQueue> _queue = new();
    private readonly Mock<ISyncService> _sync = new();
    private readonly Mock<INetworkService> _network = new();
    private readonly Mock<IAuthService> _auth = new();
    private readonly Mock<IShakeDetector> _shake = new();
    private readonly Mock<INavigationService> _nav = new();
    private readonly Mock<IDialogService> _dialog = new();
    private readonly Mock<ILogger<PartsListViewModel>> _logger = new();

    public PartsListViewModelTests()
    {
        _queue.Setup(q => q.GetPendingAsync()).ReturnsAsync(new List<SyncQueueItem>());
        _parts.Setup(p => p.SearchAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<SparePart> { TestData.Pads(), TestData.Brushes() });
    }

    private PartsListViewModel CreateSut(UserRole role = UserRole.Storekeeper) =>
        new(_parts.Object, _queue.Object, _sync.Object, _network.Object, TestData.SessionAs(role).Object, _auth.Object,
            _shake.Object, _nav.Object, _dialog.Object, new InlineMainThread(), _logger.Object);

    [Fact]
    public async Task Load_FillsPartsAndCountsShortages()
    {
        var vm = CreateSut();

        await vm.LoadCommand.ExecuteAsync(null);

        vm.Parts.Should().HaveCount(2);
        vm.Summary.Should().Be("Позицій: 2, нижче мінімуму: 1");
    }

    [Fact]
    public void ChangingSearchOrFilters_ReloadsWithCriteria()
    {
        var vm = CreateSut();

        vm.SearchText = "колодка";
        vm.SelectedCategory = "Гальмівна система";
        vm.OnlyLow = true;

        _parts.Verify(p => p.SearchAsync("колодка", "Гальмівна система", true), Times.Once);
    }

    [Fact]
    public async Task Load_RepositoryFails_LogsErrorAndShowsMessage()
    {
        _parts.Setup(p => p.SearchAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool>()))
            .ThrowsAsync(new IOException("database is locked"));
        var vm = CreateSut();

        await vm.LoadCommand.ExecuteAsync(null);

        vm.SyncMessage.Should().Contain("Не вдалося");
        _logger.VerifyLogged(LogLevel.Error, Times.Once());
    }

    [Theory]
    [InlineData(UserRole.Administrator, true)]
    [InlineData(UserRole.Storekeeper, false)]
    public void IsAdmin_ControlsAdminActionsVisibility(UserRole role, bool expected) =>
        CreateSut(role).IsAdmin.Should().Be(expected);

    [Fact]
    public async Task Add_AsStorekeeper_IsDeniedAtCommandLevel()
    {
        var vm = CreateSut(UserRole.Storekeeper);

        await vm.AddCommand.ExecuteAsync(null);

        _dialog.Verify(d => d.AlertAsync("Доступ заборонено", It.IsAny<string>()), Times.Once);
        _nav.Verify(n => n.GoToAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>?>()), Times.Never);
        _logger.VerifyLogged(LogLevel.Warning, Times.Once());
    }

    [Fact]
    public async Task Add_AsAdministrator_OpensEditForm()
    {
        await CreateSut(UserRole.Administrator).AddCommand.ExecuteAsync(null);
        _nav.Verify(n => n.GoToAsync(Routes.PartEdit, null), Times.Once);
    }

    [Fact]
    public async Task Open_PassesPartObjectToDetailPage()
    {
        var part = TestData.Pads();

        await CreateSut().OpenCommand.ExecuteAsync(part);

        _nav.Verify(n => n.GoToAsync(Routes.PartDetail,
            It.Is<IDictionary<string, object>>(p => ReferenceEquals(p["Part"], part))), Times.Once);
    }

    [Fact]
    public void Shake_OpensQuickInventoryAndStopsSensor()
    {
        _shake.Setup(s => s.IsSupported).Returns(true);
        var vm = CreateSut();
        vm.StartSensors();

        _shake.Raise(s => s.Shaken += null, EventArgs.Empty);

        _nav.Verify(n => n.GoToAsync(Routes.Inventory, null), Times.Once);
        _shake.Verify(s => s.Stop(), Times.Once);
    }

    [Fact]
    public void RepositoryChangedOnAnotherPage_RefreshesList()
    {
        var vm = CreateSut();

        _parts.Raise(p => p.Changed += null, EventArgs.Empty);

        vm.Parts.Should().HaveCount(2);
    }

    [Fact]
    public void ResultReturnedFromForm_IsShown()
    {
        var vm = CreateSut();
        vm.ApplyQueryAttributes(new Dictionary<string, object> { ["SavedPartId"] = 5 });
        vm.SyncMessage.Should().Be("Збережено запчастину Id = 5");
    }

    [Fact]
    public void NetworkLost_ShowsOfflineIndicator()
    {
        _network.Setup(n => n.IsOnline).Returns(true);
        var vm = CreateSut();
        _network.Setup(n => n.IsOnline).Returns(false);
        _network.Setup(n => n.ConnectionText).Returns("Мережа: офлайн");

        _network.Raise(n => n.StatusChanged += null, _network.Object, false);

        vm.IsOnline.Should().BeFalse();
        vm.SyncMessage.Should().StartWith("Офлайн");
    }
}

public class PartDetailViewModelTests
{
    private readonly Mock<ISparePartRepository> _parts = new();
    private readonly Mock<IMovementRepository> _movements = new();
    private readonly Mock<IPhotoService> _photos = new();
    private readonly Mock<INavigationService> _nav = new();
    private readonly Mock<IDialogService> _dialog = new();

    public PartDetailViewModelTests()
    {
        _movements.Setup(m => m.GetHistoryAsync(It.IsAny<int?>(), It.IsAny<int>())).ReturnsAsync(new List<MovementRow>());
    }

    private PartDetailViewModel CreateSut(UserRole role, SparePart part)
    {
        _parts.Setup(p => p.GetByIdAsync(part.Id)).ReturnsAsync(part);
        var vm = new PartDetailViewModel(_parts.Object, _movements.Object, _photos.Object, TestData.SessionAs(role).Object,
            _nav.Object, _dialog.Object, NullLogger<PartDetailViewModel>.Instance);
        vm.ApplyQueryAttributes(new Dictionary<string, object> { ["Part"] = part });
        return vm;
    }

    [Fact]
    public void OpenedWithPartObject_LoadsCardAndHistory()
    {
        var vm = CreateSut(UserRole.Storekeeper, TestData.Pads());

        vm.Title.Should().Be("Гальмівна колодка чавунна (ЛК-ГС-0142)");
        vm.IsAdmin.Should().BeFalse("ціну закупівлі комірник не бачить");
        _movements.Verify(m => m.GetHistoryAsync(1, 20), Times.Once);
    }

    [Fact]
    public async Task Edit_AsStorekeeper_IsDenied()
    {
        var vm = CreateSut(UserRole.Storekeeper, TestData.Pads());

        await vm.EditCommand.ExecuteAsync(null);

        _dialog.Verify(d => d.AlertAsync("Доступ заборонено", It.IsAny<string>()), Times.Once);
        _nav.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Delete_AsAdministratorWithStock_IsRejected()
    {
        var vm = CreateSut(UserRole.Administrator, TestData.Pads(qty: 5));

        await vm.DeleteCommand.ExecuteAsync(null);

        _dialog.Verify(d => d.AlertAsync("Видалення неможливе", It.IsAny<string>()), Times.Once);
        _parts.Verify(p => p.DeleteAsync(It.IsAny<SparePart>()), Times.Never);
    }

    [Fact]
    public async Task Delete_AsAdministratorEmptyConfirmed_DeletesAndGoesBack()
    {
        _dialog.Setup(d => d.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        var vm = CreateSut(UserRole.Administrator, TestData.Pads(qty: 0));

        await vm.DeleteCommand.ExecuteAsync(null);

        _parts.Verify(p => p.DeleteAsync(It.Is<SparePart>(s => s.Id == 1)), Times.Once);
        _nav.Verify(n => n.GoBackAsync(), Times.Once);
    }

    [Theory]
    [InlineData(MovementKind.Receipt)]
    [InlineData(MovementKind.Issue)]
    public async Task MovementCommands_PassPartAndKindToForm(MovementKind kind)
    {
        var vm = CreateSut(UserRole.Storekeeper, TestData.Pads());

        await (kind == MovementKind.Receipt ? vm.ReceiptCommand : vm.IssueCommand).ExecuteAsync(null);

        _nav.Verify(n => n.GoToAsync(Routes.Movement, It.Is<IDictionary<string, object>>(p =>
            ((SparePart)p["Part"]).Id == 1 && (MovementKind)p["Kind"] == kind)), Times.Once);
    }

    [Fact]
    public async Task TakePhoto_SavesPhotoPathToPart()
    {
        _photos.Setup(p => p.CaptureAsync("ЛК-ГС-0142")).ReturnsAsync(new PhotoResult("/data/photos/part_ЛКГС0142.jpg", null));
        var vm = CreateSut(UserRole.Storekeeper, TestData.Pads());

        await vm.TakePhotoCommand.ExecuteAsync(null);

        _parts.Verify(p => p.SaveAsync(It.Is<SparePart>(s => s.PhotoPath == "/data/photos/part_ЛКГС0142.jpg")), Times.Once);
        vm.Message.Should().Be("Фото позиції оновлено");
    }

    [Fact]
    public async Task TakePhoto_PermissionDenied_ShowsReasonWithoutSaving()
    {
        _photos.Setup(p => p.CaptureAsync(It.IsAny<string>()))
            .ReturnsAsync(new PhotoResult(null, "Немає дозволу на камеру. Надайте його в налаштуваннях застосунку."));
        var vm = CreateSut(UserRole.Storekeeper, TestData.Pads());

        await vm.TakePhotoCommand.ExecuteAsync(null);

        vm.Message.Should().StartWith("Немає дозволу на камеру");
        _parts.Verify(p => p.SaveAsync(It.IsAny<SparePart>()), Times.Never);
    }
}
