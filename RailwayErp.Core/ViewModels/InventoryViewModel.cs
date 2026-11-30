using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.ViewModels;

// Рядок інвентаризації: облікова кількість і фактично пораховано
public partial class InventoryLine : ObservableObject
{
    public InventoryLine(SparePart part)
    {
        Part = part;
        _counted = part.Quantity.ToString();
    }

    public SparePart Part { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Difference), nameof(DifferenceText), nameof(HasDifference))]
    private string _counted;

    public int? CountedValue => int.TryParse(Counted, out var v) && v >= 0 ? v : null;
    public int Difference => (CountedValue ?? Part.Quantity) - Part.Quantity;
    public bool HasDifference => Difference != 0;
    public string DifferenceText => Difference switch
    {
        > 0 => $"надлишок +{Difference}",
        < 0 => $"нестача {Difference}",
        _ => "збігається"
    };
}

// Швидка інвентаризація (відкривається струшуванням пристрою або кнопкою):
// розбіжності оформлюються надходженням (надлишок) або видачею (нестача)
public partial class InventoryViewModel : ObservableObject
{
    private readonly ISparePartRepository _parts;
    private readonly IMovementRepository _movements;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly ILogger<InventoryViewModel> _logger;

    public InventoryViewModel(ISparePartRepository parts, IMovementRepository movements, ISessionService session,
        INavigationService navigation, ILogger<InventoryViewModel> logger)
    {
        _parts = parts;
        _movements = movements;
        _session = session;
        _navigation = navigation;
        _logger = logger;
    }

    public ObservableCollection<InventoryLine> Lines { get; } = new();

    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _isError;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Lines.Clear();
        foreach (var p in await _parts.GetAllAsync())
            Lines.Add(new InventoryLine(p));
        Message = $"Позицій до перевірки: {Lines.Count}";
        IsError = false;
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        var invalid = Lines.Where(l => l.CountedValue is null).Select(l => l.Part.Article).ToList();
        if (invalid.Count > 0)
        {
            Message = $"Некоректна кількість: {string.Join(", ", invalid)}";
            IsError = true;
            return;
        }

        var user = _session.Current?.Login ?? string.Empty;
        var changed = 0;
        foreach (var line in Lines.Where(l => l.HasDifference))
        {
            if (line.Difference > 0)
                await _movements.AddReceiptAsync(new StockReceipt
                {
                    SparePartId = line.Part.Id, Quantity = line.Difference, Date = DateTime.Now,
                    DocumentNumber = $"ІНВ-{DateTime.Now:yyyyMMdd}", Supplier = "Інвентаризація (надлишок)", CreatedBy = user
                });
            else
                await _movements.AddIssueAsync(new StockIssue
                {
                    SparePartId = line.Part.Id, Quantity = -line.Difference, Date = DateTime.Now,
                    IssuedTo = "Інвентаризація (нестача)", Note = "Списання за результатами інвентаризації", CreatedBy = user
                });
            changed++;
        }
        _logger.LogInformation("Інвентаризацію завершено: перевірено {Total} позицій, розбіжностей {Changed}", Lines.Count, changed);
        await LoadAsync();
        Message = changed == 0 ? "Розбіжностей не виявлено" : $"Оформлено розбіжностей: {changed}";
    }

    [RelayCommand]
    private Task BackAsync() => _navigation.GoBackAsync();
}
