using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.ViewModels;

// Журнал руху: надходження та видачі з фільтром за типом
public partial class MovementsViewModel : ObservableObject
{
    private readonly IMovementRepository _movements;
    private readonly ILogger<MovementsViewModel> _logger;
    private List<MovementRow> _all = new();

    public MovementsViewModel(IMovementRepository movements, ILogger<MovementsViewModel> logger)
    {
        _movements = movements;
        _logger = logger;
    }

    public ObservableCollection<MovementRow> Rows { get; } = new();

    public IReadOnlyList<string> Filters { get; } = new[] { "Усі операції", "Надходження", "Видачі" };

    [ObservableProperty] private int _filterIndex;
    [ObservableProperty] private string _summary = string.Empty;

    partial void OnFilterIndexChanged(int value) => Apply();

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            _all = await _movements.GetHistoryAsync(null, 200);
            Apply();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка завантаження журналу руху");
            Summary = "Не вдалося завантажити журнал — деталі в журналі";
        }
    }

    private void Apply()
    {
        Rows.Clear();
        foreach (var r in _all.Where(r => FilterIndex switch
                 {
                     1 => r.Kind == MovementKind.Receipt,
                     2 => r.Kind == MovementKind.Issue,
                     _ => true
                 }))
            Rows.Add(r);
        Summary = $"Операцій: {Rows.Count} (надходжень {_all.Count(r => r.Kind == MovementKind.Receipt)}, " +
                  $"видач {_all.Count(r => r.Kind == MovementKind.Issue)})";
    }
}
