using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.ViewModels;

// Створення/редагування позиції складу (лише адміністратор) з валідацією та чернеткою форми
public partial class PartEditViewModel : ObservableObject, IQueryReceiver
{
    public const string DraftKey = "part_edit";

    private readonly ISparePartRepository _parts;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly IDialogService _dialog;
    private readonly IDraftStore _drafts;
    private readonly ILogger<PartEditViewModel> _logger;
    private SparePart _part = new();

    public PartEditViewModel(ISparePartRepository parts, ISessionService session, INavigationService navigation,
        IDialogService dialog, IDraftStore drafts, IAppStateService state, ILogger<PartEditViewModel> logger)
    {
        _parts = parts;
        _session = session;
        _navigation = navigation;
        _dialog = dialog;
        _drafts = drafts;
        _logger = logger;
        // застосунок згорнули — незбережена форма зберігається як чернетка
        state.AppStopped += (_, _) => SaveDraft();
    }

    [ObservableProperty] private string _header = "Нова позиція складу";
    [ObservableProperty] private bool _isNew = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _article = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _name = string.Empty;

    [ObservableProperty] private string _category = PartCategories.Items[0];
    [ObservableProperty] private string _unit = "шт";
    [ObservableProperty] private string _quantity = "0";
    [ObservableProperty] private string _minQuantity = "0";
    [ObservableProperty] private string _storageCell = string.Empty;
    [ObservableProperty] private string _purchasePrice = string.Empty;
    [ObservableProperty] private string _error = string.Empty;
    [ObservableProperty] private string _info = string.Empty;

    public IReadOnlyList<string> Categories => PartCategories.Items;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("Part", out var obj) && obj is SparePart part)
        {
            _part = part.Clone();
            IsNew = false;
            Header = $"Редагування: {part.Article}";
            Article = part.Article;
            Name = part.Name;
            Category = part.Category;
            Unit = part.Unit;
            Quantity = part.Quantity.ToString(CultureInfo.InvariantCulture);
            MinQuantity = part.MinQuantity.ToString(CultureInfo.InvariantCulture);
            StorageCell = part.StorageCell;
            PurchasePrice = part.PurchasePrice ?? string.Empty;
        }
        else
        {
            RestoreDraft();
        }
    }

    private bool CanSave() => !string.IsNullOrWhiteSpace(Article) && !string.IsNullOrWhiteSpace(Name);

    // перелік помилок валідації (порожній — дані коректні)
    public List<string> Validate()
    {
        var errors = new List<string>();
        if (!Regex.IsMatch(Article.Trim().ToUpperInvariant(), @"^[А-ЯҐЄІЇA-Z]{2}-[А-ЯҐЄІЇA-Z]{2}-\d{4}$"))
            errors.Add("Інвентарний номер у форматі ЛК-ТЕ-0142");
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length < 3)
            errors.Add("Назва — щонайменше 3 символи");
        if (!int.TryParse(Quantity, out var q) || q < 0)
            errors.Add("Початковий залишок — ціле число ≥ 0");
        if (!int.TryParse(MinQuantity, out var m) || m < 0)
            errors.Add("Мінімальний залишок — ціле число ≥ 0");
        if (PurchasePrice.Length > 0 && !decimal.TryParse(PurchasePrice.Replace(',', '.'), NumberStyles.Number,
                CultureInfo.InvariantCulture, out _))
            errors.Add("Ціна закупівлі — число, наприклад 1250.50");
        return errors;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        // перевірка ролі в команді — навіть якщо форму відкрили в обхід прихованої кнопки
        if (!_session.IsInRole(UserRole.Administrator))
        {
            _logger.LogWarning("Відмова в доступі: {Login} намагався зберегти позицію складу", _session.Current?.Login);
            await _dialog.AlertAsync("Доступ заборонено", "Змінювати довідник запчастин може лише адміністратор");
            return;
        }
        var errors = Validate();
        if (errors.Count > 0)
        {
            Error = string.Join("\n", errors);
            _logger.LogWarning("Позицію не збережено: {Errors}", string.Join("; ", errors));
            return;
        }

        _part.Article = Article.Trim().ToUpperInvariant();
        _part.Name = Name.Trim();
        _part.Category = Category;
        _part.Unit = Unit.Trim();
        if (IsNew) _part.Quantity = int.Parse(Quantity);
        _part.MinQuantity = int.Parse(MinQuantity);
        _part.StorageCell = StorageCell.Trim();
        _part.PurchasePrice = PurchasePrice.Trim().Replace(',', '.');
        try
        {
            await _parts.SaveAsync(_part);
        }
        catch (InvalidOperationException ex)
        {
            Error = ex.Message;
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка збереження позиції {Article}", _part.Article);
            Error = "Не вдалося зберегти — деталі в журналі";
            return;
        }
        _drafts.Clear(DraftKey);
        // результат повертається на попередню сторінку
        await _navigation.GoToAsync("..", new Dictionary<string, object> { ["SavedPartId"] = _part.Id });
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        _drafts.Clear(DraftKey);
        await _navigation.GoBackAsync();
    }

    public void SaveDraft()
    {
        if (!IsNew || (string.IsNullOrWhiteSpace(Article) && string.IsNullOrWhiteSpace(Name))) return;
        _drafts.Save(DraftKey, new PartDraft(Article, Name, Category, Unit, Quantity, MinQuantity, StorageCell));
        _logger.LogInformation("Чернетку форми позиції збережено (застосунок згорнуто)");
    }

    private void RestoreDraft()
    {
        var d = _drafts.Load<PartDraft>(DraftKey);
        if (d is null) return;
        (Article, Name, Category, Unit, Quantity, MinQuantity, StorageCell) =
            (d.Article, d.Name, d.Category, d.Unit, d.Quantity, d.MinQuantity, d.StorageCell);
        Info = "Відновлено незбережену форму";
    }

    // ціна закупівлі в чернетку не потрапляє (Preferences не шифруються)
    public record PartDraft(string Article, string Name, string Category, string Unit, string Quantity,
        string MinQuantity, string StorageCell);
}
