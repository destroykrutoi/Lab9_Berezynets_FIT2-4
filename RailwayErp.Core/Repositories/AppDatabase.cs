using SQLite;

namespace RailwayErp.Core.Repositories;

// Підключення до SQLite та версіонування схеми через PRAGMA user_version.
// Кожна міграція — явний SQL, тому видно, як схема змінювалася від версії до версії.
public class AppDatabase
{
    public const int SchemaVersion = 4;
    public const string FileName = "warehouse.db3";

    private readonly SQLiteAsyncConnection _db;
    private readonly IAppStateService _state;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;

    public AppDatabase(IAppPaths paths, IAppStateService state)
        : this(Path.Combine(paths.DataDirectory, FileName), state)
    {
    }

    public AppDatabase(string dbPath, IAppStateService state)
    {
        DbPath = dbPath;
        _state = state;
        _db = new SQLiteAsyncConnection(dbPath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
    }

    public string DbPath { get; }

    public Task CloseAsync() => _db.CloseAsync();

    public async Task<SQLiteAsyncConnection> GetConnectionAsync()
    {
        if (_initialized) return _db;
        await _initLock.WaitAsync();
        try
        {
            if (!_initialized)
            {
                await MigrateAsync(SchemaVersion);
                _initialized = true;
            }
        }
        finally
        {
            _initLock.Release();
        }
        return _db;
    }

    public async Task<int> GetVersionAsync() => await _db.ExecuteScalarAsync<int>("PRAGMA user_version");

    // для інтеграційних тестів: довести схему лише до вказаної версії (імітація старої БД)
    internal Task MigrateToAsync(int target) => MigrateAsync(target);

    internal SQLiteAsyncConnection RawConnection => _db;

    private async Task MigrateAsync(int target)
    {
        var version = await GetVersionAsync();

        if (version < 1 && target >= 1)
        {
            await _db.ExecuteAsync(@"CREATE TABLE IF NOT EXISTS SparePart (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Article VARCHAR(20) NOT NULL UNIQUE,
                Name VARCHAR(100) NOT NULL,
                Category VARCHAR(40),
                Unit VARCHAR(10),
                Quantity INTEGER NOT NULL DEFAULT 0,
                StorageCell VARCHAR(20),
                PurchasePrice TEXT,
                PhotoPath TEXT,
                UpdatedAt BIGINT NOT NULL DEFAULT 0)");
            await SetVersionAsync(1, "створено таблицю SparePart");
        }

        if (version < 2 && target >= 2)
        {
            await _db.ExecuteAsync(@"CREATE TABLE IF NOT EXISTS StockReceipt (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SparePartId INTEGER NOT NULL REFERENCES SparePart(Id),
                Quantity INTEGER NOT NULL,
                Date BIGINT NOT NULL,
                DocumentNumber VARCHAR(30),
                Supplier VARCHAR(80),
                CreatedBy VARCHAR(50))");
            await _db.ExecuteAsync(@"CREATE TABLE IF NOT EXISTS StockIssue (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SparePartId INTEGER NOT NULL REFERENCES SparePart(Id),
                Quantity INTEGER NOT NULL,
                Date BIGINT NOT NULL,
                IssuedTo VARCHAR(80),
                Note VARCHAR(200),
                CreatedBy VARCHAR(50))");
            await _db.ExecuteAsync("CREATE INDEX IF NOT EXISTS IX_StockReceipt_SparePartId ON StockReceipt(SparePartId)");
            await _db.ExecuteAsync("CREATE INDEX IF NOT EXISTS IX_StockIssue_SparePartId ON StockIssue(SparePartId)");
            await SetVersionAsync(2, "створено таблиці StockReceipt і StockIssue (зв'язок з SparePart)");
        }

        if (version < 3 && target >= 3)
        {
            await _db.CreateTableAsync<SyncQueueItem>();
            await SetVersionAsync(3, "створено таблицю SyncQueue");
        }

        // демонстраційна міграція: новий стовпець в існуючій таблиці без втрати даних
        if (version < 4 && target >= 4)
        {
            await _db.ExecuteAsync("ALTER TABLE SparePart ADD COLUMN MinQuantity INTEGER NOT NULL DEFAULT 0");
            await SetVersionAsync(4, "до SparePart додано стовпець MinQuantity (мінімальний залишок)");
        }
    }

    private async Task SetVersionAsync(int version, string description)
    {
        await _db.ExecuteAsync($"PRAGMA user_version = {version}");
        _state.Log($"Міграція БД: v{version} — {description}");
    }
}
