using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.ViewModels;

// Надходження або видача запчастини з валідацією та чернеткою форми
public partial class MovementEditViewModel : ObservableObject, IQueryReceiver
{
    public const string DraftKey = "movement";

    private readonly IMovementRepository _movements;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly IDraftStore _drafts;
    private readonly ISyncService _sync;
    private readonly INetworkService _network;
    private readonly ILogger<MovementEditViewModel> _logger;

    public MovementEditViewModel(IMovementRepository movements, ISessionService session, INavigationService navigation,
        IDraftStore drafts, ISyncService sync, INetworkService network, IAppStateService state,
        ILogger<MovementEditViewModel> logger)
    {
        _movements = movements;
        _session = session;
        _navigation = navigation;
        _drafts = drafts;
        _sync = sync;
        _network = network;
        _logger = logger;
        state.AppStopped += (_, _) => SaveDraft();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Header), nameof(IsReceipt), nameof(IsIssue))]
    private MovementKind _kind = MovementKind.Receipt;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Header), nameof(StockText))]
    private SparePart? _part;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _quantity = string.Empty;

    [ObservableProperty] private string _documentNumber = string.Empty;
    [ObservableProperty] private string _supplier = string.Empty;
    [ObservableProperty] private string _issuedTo = string.Empty;
    [ObservableProperty] private string _note = string.Empty;
    [ObservableProperty] private string _error = string.Empty;
    [ObservableProperty] private string _info = string.Empty;

    public bool IsReceipt => Kind == MovementKind.Receipt;
    public bool IsIssue => Kind == MovementKind.Issue;
    public string Header => $"{(IsReceipt ? "Надходження" : "Видача")}: {Part?.Name}";
    public string StockText => Part is null ? string.Empty : $"Зараз на складі: {Part.QuantityText}";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("Part", out var p) && p is SparePart part) Part = part;
        if (query.TryGetValue("Kind", out var k) && k is MovementKind kind) Kind = kind;
        RestoreDraft();
    }

    private bool CanSave() => int.TryParse(Quantity, out var q) && q > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Part is null) return;
        var qty = int.Parse(Quantity);
        if (IsReceipt && string.IsNullOrWhiteSpace(DocumentNumber))
        {
            Error = "Вкажіть номер прибуткової накладної";
            return;
        }
        if (IsIssue && string.IsNullOrWhiteSpace(IssuedTo))
        {
            Error = "Вкажіть, кому видано (депо, локомотив)";
            return;
        }
        if (IsIssue && qty > Part.Quantity)
        {
            Error = $"Недостатньо на складі: є {Part.Quantity} {Part.Unit}";
            _logger.LogWarning("Видачу не збережено: {Article} — є {Available}, запитано {Requested}", Part.Article, Part.Quantity, qty);
            return;
        }

        var user = _session.Current?.Login ?? string.Empty;
        try
        {
            if (IsReceipt)
                await _movements.AddReceiptAsync(new StockReceipt
                {
                    SparePartId = Part.Id, Quantity = qty, Date = DateTime.Now,
                    DocumentNumber = DocumentNumber.Trim(), Supplier = Supplier.Trim(), CreatedBy = user
                });
            else
                await _movements.AddIssueAsync(new StockIssue
                {
                    SparePartId = Part.Id, Quantity = qty, Date = DateTime.Now,
                    IssuedTo = IssuedTo.Trim(), Note = Note.Trim(), CreatedBy = user
                });
        }
        catch (InsufficientStockException ex)
        {
            Error = ex.Message;
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка збереження операції {Kind} для {Article}", Kind, Part.Article);
            Error = "Не вдалося зберегти операцію — деталі в журналі";
            return;
        }

        _drafts.Clear(DraftKey);
        if (_network.IsOnline) await _sync.SyncAsync();
        await _navigation.GoToAsync("..", new Dictionary<string, object> { ["Saved"] = true });
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        _drafts.Clear(DraftKey);
        await _navigation.GoBackAsync();
    }

    public void SaveDraft()
    {
        if (Part is null || (string.IsNullOrWhiteSpace(Quantity) && string.IsNullOrWhiteSpace(DocumentNumber)
                                                                   && string.IsNullOrWhiteSpace(IssuedTo))) return;
        _drafts.Save(DraftKey, new MovementDraft(Part.Id, Kind, Quantity, DocumentNumber, Supplier, IssuedTo, Note));
        _logger.LogInformation("Чернетку операції {Kind} збережено (застосунок згорнуто)", Kind);
    }

    private void RestoreDraft()
    {
        var d = _drafts.Load<MovementDraft>(DraftKey);
        if (d is null || Part is null || d.PartId != Part.Id || d.Kind != Kind) return;
        (Quantity, DocumentNumber, Supplier, IssuedTo, Note) = (d.Quantity, d.DocumentNumber, d.Supplier, d.IssuedTo, d.Note);
        Info = "Відновлено незбережену форму";
    }

    public record MovementDraft(int PartId, MovementKind Kind, string Quantity, string DocumentNumber, string Supplier,
        string IssuedTo, string Note);
}
