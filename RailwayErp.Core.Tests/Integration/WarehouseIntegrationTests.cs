namespace RailwayErp.Core.Tests.Integration;

// Інтеграційні тести: справжні репозиторії на тимчасовому файлі SQLite
public class WarehouseIntegrationTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"warehouse_{Guid.NewGuid():N}.db3");
    private readonly AppStateService _state = new(NullLogger<AppStateService>.Instance);
    private AppDatabase _db = null!;
    private SyncQueue _queue = null!;
    private SparePartRepository _parts = null!;
    private MovementRepository _movements = null!;

    public async Task InitializeAsync()
    {
        _db = new AppDatabase(_dbPath, _state);
        await _db.GetConnectionAsync();
        _queue = new SyncQueue(_db, _state);
        _parts = new SparePartRepository(_db, new AesCryptoService(new InMemorySecureStore()), _queue,
            NullLogger<SparePartRepository>.Instance);
        _movements = new MovementRepository(_db, _queue, _parts, NullLogger<MovementRepository>.Instance);
    }

    public async Task DisposeAsync()
    {
        await _db.CloseAsync();
        File.Delete(_dbPath);
    }

    private static SparePart NewPads() => new()
    {
        Article = "ЛК-ГС-0142", Name = "Гальмівна колодка чавунна", Category = "Гальмівна система",
        Quantity = 40, MinQuantity = 20, StorageCell = "A-01-3", PurchasePrice = "1250.50"
    };

    [Fact]
    public async Task SparePart_CrudCycle_EncryptsPriceAndQueuesChanges()
    {
        var part = NewPads();
        await _parts.SaveAsync(part);                                         // Create
        part.MinQuantity = 25;
        await _parts.SaveAsync(part);                                         // Update
        var loaded = await _parts.GetByIdAsync(part.Id);                      // Read

        loaded!.MinQuantity.Should().Be(25);
        loaded.PurchasePrice.Should().Be("1250.50");
        var raw = await (await _db.GetConnectionAsync())
            .ExecuteScalarAsync<string>("SELECT PurchasePrice FROM SparePart WHERE Id = ?", part.Id);
        raw.Should().StartWith("enc:").And.NotContain("1250");

        part.Quantity = 0;
        await _parts.DeleteAsync(part);                                       // Delete
        (await _parts.GetByIdAsync(part.Id)).Should().BeNull();
        (await _queue.GetPendingAsync()).Select(q => q.Operation).Should().Equal("Insert", "Update", "Delete");
    }

    [Fact]
    public async Task DuplicateArticle_IsRejectedByUniqueIndex()
    {
        await _parts.SaveAsync(NewPads());

        var act = () => _parts.SaveAsync(NewPads());

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*уже використовується*");
    }

    [Fact]
    public async Task ReceiptAndIssue_ChangeStockInTransactionAndAppearInHistory()
    {
        var part = NewPads();
        await _parts.SaveAsync(part);

        await _movements.AddReceiptAsync(new StockReceipt { SparePartId = part.Id, Quantity = 30, Date = DateTime.Now.AddMinutes(-5),
                                                            DocumentNumber = "ПН-2026/1187" });
        await _movements.AddIssueAsync(new StockIssue { SparePartId = part.Id, Quantity = 8, Date = DateTime.Now,
                                                        IssuedTo = "Депо ТЧ-1" });

        (await _parts.GetByIdAsync(part.Id))!.Quantity.Should().Be(62);
        var history = await _movements.GetHistoryAsync(part.Id);
        history.Select(h => h.QuantityText).Should().Equal("−8 шт", "+30 шт");
        (await _queue.GetPendingAsync()).Select(q => q.EntityType)
            .Should().Equal(nameof(SparePart), nameof(StockReceipt), nameof(StockIssue));
    }

    [Fact]
    public async Task Issue_MoreThanStock_ThrowsAndStockUnchanged()
    {
        var part = NewPads();
        part.Quantity = 5;
        await _parts.SaveAsync(part);

        var act = () => _movements.AddIssueAsync(new StockIssue { SparePartId = part.Id, Quantity = 6, IssuedTo = "Депо" });

        (await act.Should().ThrowAsync<InsufficientStockException>()).Which.Available.Should().Be(5);
        (await _parts.GetByIdAsync(part.Id))!.Quantity.Should().Be(5);
    }

    [Fact]
    public async Task Search_ByTextCategoryAndShortage()
    {
        await _parts.SaveAsync(NewPads());
        await _parts.SaveAsync(new SparePart { Article = "ЛК-ЕО-0217", Name = "Щітка тягового двигуна ЕК-4",
                                               Category = "Електрообладнання", Quantity = 6, MinQuantity = 12 });

        (await _parts.SearchAsync("щітка", null, false)).Should().ContainSingle();
        (await _parts.SearchAsync(null, "Гальмівна система", false)).Should().ContainSingle();
        (await _parts.SearchAsync(null, PartCategories.All, onlyLow: true)).Single().Article.Should().Be("ЛК-ЕО-0217");
    }
}

public class MigrationIntegrationTests
{
    [Fact]
    public async Task MigrationV4_AddsMinQuantityAndKeepsExistingData()
    {
        var path = Path.Combine(Path.GetTempPath(), $"migration_{Guid.NewGuid():N}.db3");
        var state = new AppStateService(NullLogger<AppStateService>.Instance);
        try
        {
            // «стара» БД версії 3 з даними
            var old = new AppDatabase(path, state);
            await old.MigrateToAsync(3);
            await old.RawConnection.ExecuteAsync(
                "INSERT INTO SparePart (Article, Name, Quantity) VALUES ('ЛК-ХЧ-0508', 'Підшипник буксовий 2726', 14)");
            (await old.GetVersionAsync()).Should().Be(3);
            await old.CloseAsync();

            // новий запуск застосунку застосовує міграцію v4
            var db = new AppDatabase(path, state);
            var conn = await db.GetConnectionAsync();

            (await db.GetVersionAsync()).Should().Be(AppDatabase.SchemaVersion);
            var part = await conn.Table<SparePart>().FirstAsync();
            part.Name.Should().Be("Підшипник буксовий 2726");
            part.Quantity.Should().Be(14);
            part.MinQuantity.Should().Be(0);
            await db.CloseAsync();
        }
        finally
        {
            File.Delete(path);
        }
    }
}
