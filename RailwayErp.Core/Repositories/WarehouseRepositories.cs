using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.Repositories;

public interface ISparePartRepository
{
    Task<List<SparePart>> GetAllAsync();
    Task<List<SparePart>> SearchAsync(string? text, string? category, bool onlyLow);
    Task<SparePart?> GetByIdAsync(int id);
    Task<SparePart?> GetByArticleAsync(string article);
    Task<int> SaveAsync(SparePart part);
    Task<int> DeleteAsync(SparePart part);
    event EventHandler? Changed;
}

public interface IMovementRepository
{
    Task<StockReceipt> AddReceiptAsync(StockReceipt receipt);
    Task<StockIssue> AddIssueAsync(StockIssue issue);
    Task<List<MovementRow>> GetHistoryAsync(int? sparePartId = null, int take = 100);
}

public class InsufficientStockException : Exception
{
    public InsufficientStockException(string article, int available, int requested)
        : base($"Недостатньо «{article}» на складі: є {available}, потрібно {requested}") =>
        (Available, Requested) = (available, requested);

    public int Available { get; }
    public int Requested { get; }
}

// Запчастини: ціна закупівлі шифрується, кожна зміна потрапляє в чергу синхронізації
public class SparePartRepository : ISparePartRepository
{
    private readonly AppDatabase _database;
    private readonly ICryptoService _crypto;
    private readonly ISyncQueue _queue;
    private readonly ILogger<SparePartRepository> _logger;

    public SparePartRepository(AppDatabase database, ICryptoService crypto, ISyncQueue queue,
        ILogger<SparePartRepository> logger)
    {
        _database = database;
        _crypto = crypto;
        _queue = queue;
        _logger = logger;
    }

    public event EventHandler? Changed;

    public async Task<List<SparePart>> GetAllAsync()
    {
        var db = await _database.GetConnectionAsync();
        var list = await db.Table<SparePart>().OrderBy(p => p.Name).ToListAsync();
        foreach (var p in list) p.PurchasePrice = await _crypto.DecryptAsync(p.PurchasePrice);
        return list;
    }

    // пошук за назвою/інвентарним номером/коміркою, фільтр за категорією та дефіцитом
    public async Task<List<SparePart>> SearchAsync(string? text, string? category, bool onlyLow)
    {
        var all = await GetAllAsync();
        IEnumerable<SparePart> q = all;
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim();
            q = q.Where(p => p.Name.Contains(t, StringComparison.CurrentCultureIgnoreCase)
                             || p.Article.Contains(t, StringComparison.OrdinalIgnoreCase)
                             || p.StorageCell.Contains(t, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrEmpty(category) && category != PartCategories.All)
            q = q.Where(p => p.Category == category);
        if (onlyLow)
            q = q.Where(p => p.Status != StockStatus.Normal);
        return q.ToList();
    }

    public async Task<SparePart?> GetByIdAsync(int id)
    {
        var db = await _database.GetConnectionAsync();
        var part = await db.FindAsync<SparePart>(id);
        if (part is null)
        {
            _logger.LogWarning("Запчастину з Id = {PartId} не знайдено", id);
            return null;
        }
        part.PurchasePrice = await _crypto.DecryptAsync(part.PurchasePrice);
        return part;
    }

    public async Task<SparePart?> GetByArticleAsync(string article)
    {
        var db = await _database.GetConnectionAsync();
        var part = await db.Table<SparePart>().FirstOrDefaultAsync(p => p.Article == article);
        if (part is not null) part.PurchasePrice = await _crypto.DecryptAsync(part.PurchasePrice);
        return part;
    }

    public async Task<int> SaveAsync(SparePart part)
    {
        var db = await _database.GetConnectionAsync();
        var isNew = part.Id == 0;
        var stored = part.Clone();
        stored.UpdatedAt = DateTime.UtcNow;
        stored.PurchasePrice = await _crypto.EncryptAsync(part.PurchasePrice);
        try
        {
            var result = isNew ? await db.InsertAsync(stored) : await db.UpdateAsync(stored);
            part.Id = stored.Id;
            part.UpdatedAt = stored.UpdatedAt;
            await _queue.EnqueueAsync(isNew ? "Insert" : "Update", nameof(SparePart), stored.Id, stored);
            // ціна закупівлі в журнал не потрапляє
            _logger.LogInformation("Запчастину {Article} «{Name}» збережено ({Operation}), залишок {Quantity}",
                part.Article, part.Name, isNew ? "Insert" : "Update", part.Quantity);
            Changed?.Invoke(this, EventArgs.Empty);
            return result;
        }
        catch (SQLite.SQLiteException ex) when (ex.Message.Contains("UNIQUE"))
        {
            _logger.LogWarning("Запчастину не збережено: інвентарний номер {Article} уже існує", part.Article);
            throw new InvalidOperationException($"Інвентарний номер «{part.Article}» уже використовується", ex);
        }
    }

    public async Task<int> DeleteAsync(SparePart part)
    {
        var db = await _database.GetConnectionAsync();
        var result = await db.DeleteAsync<SparePart>(part.Id);
        await _queue.EnqueueAsync("Delete", nameof(SparePart), part.Id, new { part.Id, UpdatedAt = DateTime.UtcNow });
        _logger.LogInformation("Запчастину {Article} видалено", part.Article);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }
}

// Надходження та видачі: запис документа й зміна залишку в одній транзакції
public class MovementRepository : IMovementRepository
{
    private readonly AppDatabase _database;
    private readonly ISyncQueue _queue;
    private readonly ISparePartRepository _parts;
    private readonly ILogger<MovementRepository> _logger;

    public MovementRepository(AppDatabase database, ISyncQueue queue, ISparePartRepository parts,
        ILogger<MovementRepository> logger)
    {
        _database = database;
        _queue = queue;
        _parts = parts;
        _logger = logger;
    }

    public async Task<StockReceipt> AddReceiptAsync(StockReceipt receipt)
    {
        if (receipt.Quantity <= 0) throw new ArgumentOutOfRangeException(nameof(receipt), "Кількість має бути більшою за 0");
        var db = await _database.GetConnectionAsync();
        await db.RunInTransactionAsync(conn =>
        {
            conn.Insert(receipt);
            conn.Execute("UPDATE SparePart SET Quantity = Quantity + ?, UpdatedAt = ? WHERE Id = ?",
                receipt.Quantity, DateTime.UtcNow.Ticks, receipt.SparePartId);
        });
        await _queue.EnqueueAsync("Insert", nameof(StockReceipt), receipt.Id, receipt);
        _logger.LogInformation("Надходження Id = {ReceiptId}: +{Quantity} до запчастини Id = {PartId}, накладна {Document}",
            receipt.Id, receipt.Quantity, receipt.SparePartId, receipt.DocumentNumber);
        return receipt;
    }

    public async Task<StockIssue> AddIssueAsync(StockIssue issue)
    {
        if (issue.Quantity <= 0) throw new ArgumentOutOfRangeException(nameof(issue), "Кількість має бути більшою за 0");
        var db = await _database.GetConnectionAsync();
        var part = await _parts.GetByIdAsync(issue.SparePartId)
                   ?? throw new InvalidOperationException($"Запчастину Id = {issue.SparePartId} не знайдено");
        if (part.Quantity < issue.Quantity)
        {
            _logger.LogWarning("Видачу відхилено: {Article} — є {Available}, запитано {Requested}",
                part.Article, part.Quantity, issue.Quantity);
            throw new InsufficientStockException(part.Article, part.Quantity, issue.Quantity);
        }
        await db.RunInTransactionAsync(conn =>
        {
            conn.Insert(issue);
            conn.Execute("UPDATE SparePart SET Quantity = Quantity - ?, UpdatedAt = ? WHERE Id = ?",
                issue.Quantity, DateTime.UtcNow.Ticks, issue.SparePartId);
        });
        await _queue.EnqueueAsync("Insert", nameof(StockIssue), issue.Id, issue);
        _logger.LogInformation("Видача Id = {IssueId}: −{Quantity} запчастини {Article} → {IssuedTo}",
            issue.Id, issue.Quantity, part.Article, issue.IssuedTo);
        return issue;
    }

    public async Task<List<MovementRow>> GetHistoryAsync(int? sparePartId = null, int take = 100)
    {
        var db = await _database.GetConnectionAsync();
        var filter = sparePartId is null ? string.Empty : " WHERE m.SparePartId = ?";
        var args = sparePartId is null ? Array.Empty<object>() : new object[] { sparePartId.Value, sparePartId.Value };
        var rows = await db.QueryAsync<MovementDto>(
            $@"SELECT * FROM (
                 SELECT 0 AS Kind, m.Id, m.SparePartId, p.Name, p.Article, m.Quantity, p.Unit, m.Date,
                        m.Supplier AS Counterparty, m.CreatedBy
                 FROM StockReceipt m JOIN SparePart p ON p.Id = m.SparePartId{filter}
                 UNION ALL
                 SELECT 1 AS Kind, m.Id, m.SparePartId, p.Name, p.Article, m.Quantity, p.Unit, m.Date,
                        m.IssuedTo AS Counterparty, m.CreatedBy
                 FROM StockIssue m JOIN SparePart p ON p.Id = m.SparePartId{filter.Replace("WHERE", "WHERE")})
               ORDER BY Date DESC LIMIT {take}", args);
        return rows.Select(r => new MovementRow((MovementKind)r.Kind, r.Id, r.SparePartId, r.Name, r.Article,
            r.Quantity, r.Unit, new DateTime(r.Date), r.Counterparty ?? string.Empty, r.CreatedBy ?? string.Empty)).ToList();
    }

    private class MovementDto
    {
        public int Kind { get; set; }
        public int Id { get; set; }
        public int SparePartId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Article { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public string Unit { get; set; } = string.Empty;
        public long Date { get; set; }
        public string? Counterparty { get; set; }
        public string? CreatedBy { get; set; }
    }
}
