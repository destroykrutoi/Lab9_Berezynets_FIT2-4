namespace RailwayErp.Core.Tests.ViewModels;

public class PartEditViewModelTests
{
    private readonly Mock<ISparePartRepository> _parts = new();
    private readonly Mock<INavigationService> _nav = new();
    private readonly Mock<IDialogService> _dialog = new();
    private readonly InMemorySettings _settings = new();
    private readonly AppStateService _state = new(NullLogger<AppStateService>.Instance);

    private PartEditViewModel CreateSut(UserRole role = UserRole.Administrator) =>
        new(_parts.Object, TestData.SessionAs(role).Object, _nav.Object, _dialog.Object, new DraftStore(_settings), _state,
            NullLogger<PartEditViewModel>.Instance);

    [Theory]
    [InlineData("ЛК-ГС-0142", true)]
    [InlineData("LK-GS-0142", true)]
    [InlineData("ЛК-ГС-142", false)]
    [InlineData("ЛКГС0142", false)]
    [InlineData("", false)]
    public void Validate_ChecksArticleFormat(string article, bool valid)
    {
        var vm = CreateSut();
        vm.Article = article;
        vm.Name = "Гальмівна колодка чавунна";

        vm.Validate().Any(e => e.Contains("Інвентарний номер")).Should().Be(!valid);
    }

    [Theory]
    [InlineData("", "Назва", false)]
    [InlineData("ЛК-ГС-0142", "", false)]
    [InlineData("ЛК-ГС-0142", "Колодка", true)]
    public void SaveCommand_CanExecute_RequiresArticleAndName(string article, string name, bool expected)
    {
        var vm = CreateSut();
        vm.Article = article;
        vm.Name = name;
        vm.SaveCommand.CanExecute(null).Should().Be(expected);
    }

    [Fact]
    public async Task Save_AsStorekeeper_IsDeniedEvenIfFormOpened()
    {
        var vm = CreateSut(UserRole.Storekeeper);
        vm.Article = "ЛК-ГС-0142";
        vm.Name = "Гальмівна колодка чавунна";

        await vm.SaveCommand.ExecuteAsync(null);

        _parts.Verify(p => p.SaveAsync(It.IsAny<SparePart>()), Times.Never);
        _dialog.Verify(d => d.AlertAsync("Доступ заборонено", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Save_Valid_SavesAndReturnsResultToPreviousPage()
    {
        _parts.Setup(p => p.SaveAsync(It.IsAny<SparePart>())).Callback<SparePart>(p => p.Id = 9).ReturnsAsync(1);
        var vm = CreateSut();
        vm.Article = "лк-гс-0142";
        vm.Name = " Гальмівна колодка чавунна ";
        vm.Quantity = "40";
        vm.MinQuantity = "20";
        vm.PurchasePrice = "1250,50";

        await vm.SaveCommand.ExecuteAsync(null);

        _parts.Verify(p => p.SaveAsync(It.Is<SparePart>(s =>
            s.Article == "ЛК-ГС-0142" && s.Name == "Гальмівна колодка чавунна" && s.Quantity == 40 &&
            s.PurchasePrice == "1250.50")), Times.Once);
        _nav.Verify(n => n.GoToAsync("..", It.Is<IDictionary<string, object>>(d => (int)d["SavedPartId"] == 9)), Times.Once);
    }

    [Fact]
    public async Task Save_DuplicateArticle_ShowsRepositoryMessage()
    {
        _parts.Setup(p => p.SaveAsync(It.IsAny<SparePart>()))
            .ThrowsAsync(new InvalidOperationException("Інвентарний номер «ЛК-ГС-0142» уже використовується"));
        var vm = CreateSut();
        vm.Article = "ЛК-ГС-0142";
        vm.Name = "Колодка";

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Error.Should().Contain("уже використовується");
        _nav.VerifyNoOtherCalls();
    }

    [Fact]
    public void AppMinimized_DraftIsSavedAndRestoredInNewForm()
    {
        var first = CreateSut();
        first.ApplyQueryAttributes(new Dictionary<string, object>());
        first.Article = "ЛК-ФЛ-0031";
        first.Name = "Фільтр паливний";
        first.PurchasePrice = "540";

        _state.NotifyStopped(); // застосунок згорнули

        var second = CreateSut();
        second.ApplyQueryAttributes(new Dictionary<string, object>());
        second.Article.Should().Be("ЛК-ФЛ-0031");
        second.Info.Should().Be("Відновлено незбережену форму");
        second.PurchasePrice.Should().BeEmpty("ціна (чутливе поле) у чернетку не зберігається");
    }
}

public class MovementEditViewModelTests
{
    private readonly Mock<IMovementRepository> _movements = new();
    private readonly Mock<INavigationService> _nav = new();
    private readonly Mock<ISyncService> _sync = new();
    private readonly Mock<INetworkService> _network = new();
    private readonly InMemorySettings _settings = new();
    private readonly AppStateService _state = new(NullLogger<AppStateService>.Instance);

    private MovementEditViewModel CreateSut(MovementKind kind, SparePart part)
    {
        var vm = new MovementEditViewModel(_movements.Object, TestData.SessionAs(UserRole.Storekeeper).Object, _nav.Object,
            new DraftStore(_settings), _sync.Object, _network.Object, _state, NullLogger<MovementEditViewModel>.Instance);
        vm.ApplyQueryAttributes(new Dictionary<string, object> { ["Part"] = part, ["Kind"] = kind });
        return vm;
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("-3", false)]
    [InlineData("abc", false)]
    [InlineData("8", true)]
    public void SaveCommand_CanExecute_RequiresPositiveQuantity(string qty, bool expected)
    {
        var vm = CreateSut(MovementKind.Issue, TestData.Pads());
        vm.Quantity = qty;
        vm.SaveCommand.CanExecute(null).Should().Be(expected);
    }

    [Fact]
    public async Task Issue_MoreThanInStock_ShowsErrorAndDoesNotSave()
    {
        var vm = CreateSut(MovementKind.Issue, TestData.Brushes()); // на складі 6
        vm.Quantity = "10";
        vm.IssuedTo = "Депо ТЧ-1, ТЕ33А-0092";

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Error.Should().Be("Недостатньо на складі: є 6 шт");
        _movements.Verify(m => m.AddIssueAsync(It.IsAny<StockIssue>()), Times.Never);
    }

    [Fact]
    public async Task Receipt_WithoutDocumentNumber_IsRejected()
    {
        var vm = CreateSut(MovementKind.Receipt, TestData.Pads());
        vm.Quantity = "30";

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Error.Should().Contain("накладної");
    }

    [Fact]
    public async Task Receipt_Valid_SavesSyncsAndReturnsResult()
    {
        _network.Setup(n => n.IsOnline).Returns(true);
        var vm = CreateSut(MovementKind.Receipt, TestData.Pads());
        vm.Quantity = "30";
        vm.DocumentNumber = "ПН-2026/1187";
        vm.Supplier = "Регіональний склад запчастин";

        await vm.SaveCommand.ExecuteAsync(null);

        _movements.Verify(m => m.AddReceiptAsync(It.Is<StockReceipt>(r => r.SparePartId == 1 && r.Quantity == 30 &&
            r.DocumentNumber == "ПН-2026/1187" && r.CreatedBy == "berezynets.storekeeper")), Times.Once);
        _sync.Verify(s => s.SyncAsync(), Times.Once);
        _nav.Verify(n => n.GoToAsync("..", It.Is<IDictionary<string, object>>(d => d.ContainsKey("Saved"))), Times.Once);
    }

    [Fact]
    public async Task Issue_Offline_SavesLocallyWithoutSync()
    {
        _network.Setup(n => n.IsOnline).Returns(false);
        var vm = CreateSut(MovementKind.Issue, TestData.Pads());
        vm.Quantity = "8";
        vm.IssuedTo = "Депо ТЧ-1, ТЕ33А-0092";

        await vm.SaveCommand.ExecuteAsync(null);

        _movements.Verify(m => m.AddIssueAsync(It.Is<StockIssue>(i => i.Quantity == 8)), Times.Once);
        _sync.Verify(s => s.SyncAsync(), Times.Never);
    }

    [Fact]
    public void Draft_RestoredOnlyForSamePartAndKind()
    {
        var vm = CreateSut(MovementKind.Issue, TestData.Pads());
        vm.Quantity = "8";
        vm.IssuedTo = "Депо ТЧ-1";
        _state.NotifyStopped();

        CreateSut(MovementKind.Issue, TestData.Pads()).IssuedTo.Should().Be("Депо ТЧ-1");
        CreateSut(MovementKind.Receipt, TestData.Pads()).Quantity.Should().BeEmpty();
        CreateSut(MovementKind.Issue, TestData.Brushes()).Quantity.Should().BeEmpty();
    }
}

public class InventoryAndMovementsViewModelTests
{
    [Fact]
    public async Task Inventory_Apply_CreatesReceiptForSurplusAndIssueForShortage()
    {
        var parts = new Mock<ISparePartRepository>();
        parts.Setup(p => p.GetAllAsync()).ReturnsAsync(() => new List<SparePart> { TestData.Pads(40), TestData.Brushes() });
        var movements = new Mock<IMovementRepository>();
        var vm = new InventoryViewModel(parts.Object, movements.Object, TestData.SessionAs(UserRole.Storekeeper).Object,
            Mock.Of<INavigationService>(), NullLogger<InventoryViewModel>.Instance);
        await vm.LoadCommand.ExecuteAsync(null);

        vm.Lines[0].Counted = "38"; // колодки: нестача 2
        vm.Lines[1].Counted = "7";  // щітки: надлишок 1
        vm.Lines[0].DifferenceText.Should().Be("нестача -2");

        await vm.ApplyCommand.ExecuteAsync(null);

        movements.Verify(m => m.AddIssueAsync(It.Is<StockIssue>(i => i.SparePartId == 1 && i.Quantity == 2)), Times.Once);
        movements.Verify(m => m.AddReceiptAsync(It.Is<StockReceipt>(r => r.SparePartId == 2 && r.Quantity == 1)), Times.Once);
        vm.Message.Should().Be("Оформлено розбіжностей: 2");
    }

    [Fact]
    public async Task Inventory_InvalidCount_IsReported()
    {
        var parts = new Mock<ISparePartRepository>();
        parts.Setup(p => p.GetAllAsync()).ReturnsAsync(new List<SparePart> { TestData.Pads() });
        var movements = new Mock<IMovementRepository>();
        var vm = new InventoryViewModel(parts.Object, movements.Object, TestData.SessionAs(UserRole.Storekeeper).Object,
            Mock.Of<INavigationService>(), NullLogger<InventoryViewModel>.Instance);
        await vm.LoadCommand.ExecuteAsync(null);
        vm.Lines[0].Counted = "сорок";

        await vm.ApplyCommand.ExecuteAsync(null);

        vm.IsError.Should().BeTrue();
        vm.Message.Should().Contain("ЛК-ГС-0142");
        movements.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Movements_FilterByKind()
    {
        var repo = new Mock<IMovementRepository>();
        repo.Setup(r => r.GetHistoryAsync(null, 200)).ReturnsAsync(new List<MovementRow>
        {
            new(MovementKind.Receipt, 1, 1, "Колодка", "ЛК-ГС-0142", 30, "шт", DateTime.Now, "Склад", "berezynets.admin"),
            new(MovementKind.Issue, 1, 1, "Колодка", "ЛК-ГС-0142", 8, "шт", DateTime.Now, "Депо ТЧ-1", "berezynets.storekeeper")
        });
        var vm = new MovementsViewModel(repo.Object, NullLogger<MovementsViewModel>.Instance);
        await vm.LoadCommand.ExecuteAsync(null);

        vm.FilterIndex = 2;

        vm.Rows.Should().ContainSingle().Which.QuantityText.Should().Be("−8 шт");
        vm.Summary.Should().Be("Операцій: 1 (надходжень 1, видач 1)");
    }
}
