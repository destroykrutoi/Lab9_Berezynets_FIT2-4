using SQLite;

namespace RailwayErp.Core.Models;

// Стан залишку для візуальної індикації в списку
public enum StockStatus
{
    Normal,
    Low,
    OutOfStock
}

// Запчастина (позиція складу)
[Table("SparePart")]
public class SparePart
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    // інвентарний (каталожний) номер, наприклад «ЛК-ТЕ-0142»
    [NotNull, MaxLength(20), Unique]
    public string Article { get; set; } = string.Empty;

    [NotNull, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(40)]
    public string Category { get; set; } = string.Empty;

    [MaxLength(10)]
    public string Unit { get; set; } = "шт";

    // поточний залишок; змінюється лише надходженнями та видачами
    public int Quantity { get; set; }

    // мінімальний залишок (стовпець додано міграцією v4)
    public int MinQuantity { get; set; }

    // місце зберігання: стелаж/комірка
    [MaxLength(20)]
    public string StorageCell { get; set; } = string.Empty;

    // ціна закупівлі — комерційна таємниця, у БД лише в зашифрованому вигляді (AES)
    public string? PurchasePrice { get; set; }

    public string? PhotoPath { get; set; }

    public DateTime UpdatedAt { get; set; }

    [Ignore]
    public StockStatus Status => Quantity <= 0 ? StockStatus.OutOfStock
        : Quantity < MinQuantity ? StockStatus.Low
        : StockStatus.Normal;

    [Ignore]
    public string StatusText => Status switch
    {
        StockStatus.OutOfStock => "Немає на складі",
        StockStatus.Low => "Нижче мінімуму",
        _ => "У наявності"
    };

    [Ignore] public string QuantityText => $"{Quantity} {Unit} (мін. {MinQuantity})";
    [Ignore] public bool HasPhoto => !string.IsNullOrEmpty(PhotoPath) && File.Exists(PhotoPath);

    public SparePart Clone() => (SparePart)MemberwiseClone();
}

// Надходження на склад (прибуткова накладна)
[Table("StockReceipt")]
public class StockReceipt
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    [Indexed, NotNull] public int SparePartId { get; set; }
    public int Quantity { get; set; }
    public DateTime Date { get; set; }
    [MaxLength(30)] public string DocumentNumber { get; set; } = string.Empty;
    [MaxLength(80)] public string Supplier { get; set; } = string.Empty;
    [MaxLength(50)] public string CreatedBy { get; set; } = string.Empty;
}

// Видача зі складу (наприклад, у депо на ремонт локомотива)
[Table("StockIssue")]
public class StockIssue
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    [Indexed, NotNull] public int SparePartId { get; set; }
    public int Quantity { get; set; }
    public DateTime Date { get; set; }
    [MaxLength(80)] public string IssuedTo { get; set; } = string.Empty;
    [MaxLength(200)] public string Note { get; set; } = string.Empty;
    [MaxLength(50)] public string CreatedBy { get; set; } = string.Empty;
}

public enum MovementKind
{
    Receipt,
    Issue
}

// Рядок історії руху (для екрана «Рух»)
public record MovementRow(MovementKind Kind, int Id, int SparePartId, string PartName, string Article, int Quantity,
    string Unit, DateTime Date, string Counterparty, string CreatedBy)
{
    public string KindText => Kind == MovementKind.Receipt ? "Надходження" : "Видача";
    public string QuantityText => (Kind == MovementKind.Receipt ? "+" : "−") + $"{Quantity} {Unit}";
    public string Title => $"{KindText}: {PartName} ({Article})";
}

// Черга офлайн-змін
[Table("SyncQueue")]
public class SyncQueueItem
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public int EntityId { get; set; }
    public string Operation { get; set; } = string.Empty; // Insert, Update, Delete
    public string PayloadJson { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public int Attempts { get; set; }
}

public static class PartCategories
{
    public const string All = "Усі категорії";

    public static readonly IReadOnlyList<string> Items = new[]
    {
        "Електрообладнання", "Гальмівна система", "Ходова частина", "Дизель", "Фільтри", "Кріплення"
    };
}
