using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.ViewModels;

// Картка запчастини: дані, історія руху, фото, переходи до надходження/видачі/редагування
public partial class PartDetailViewModel : ObservableObject, IQueryReceiver
{
    private readonly ISparePartRepository _parts;
    private readonly IMovementRepository _movements;
    private readonly IPhotoService _photos;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly IDialogService _dialog;
    private readonly ILogger<PartDetailViewModel> _logger;

    public PartDetailViewModel(ISparePartRepository parts, IMovementRepository movements, IPhotoService photos,
        ISessionService session, INavigationService navigation, IDialogService dialog, ILogger<PartDetailViewModel> logger)
    {
        _parts = parts;
        _movements = movements;
        _photos = photos;
        _session = session;
        _navigation = navigation;
        _dialog = dialog;
        _logger = logger;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private SparePart? _part;

    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public ObservableCollection<MovementRow> History { get; } = new();

    public string Title => Part is null ? "Запчастина" : $"{Part.Name} ({Part.Article})";

    // ціна закупівлі та дії з довідником — лише для адміністратора
    public bool IsAdmin => _session.IsInRole(UserRole.Administrator);

    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        try
        {
            // об'єкт, переданий зі списку, або id з deep link / після повернення з форми
            if (query.TryGetValue("Part", out var obj) && obj is SparePart part)
                await LoadAsync(part.Id);
            else if (query.TryGetValue("id", out var id) && int.TryParse(id?.ToString(), out var partId))
                await LoadAsync(partId);
            else if (Part is not null)
                await LoadAsync(Part.Id); // повернення з форми надходження/видачі
            if (query.ContainsKey("Saved")) Message = "Операцію збережено, залишок оновлено";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка відкриття картки запчастини");
            Message = "Не вдалося відкрити картку — деталі в журналі";
        }
    }

    public async Task LoadAsync(int id)
    {
        Part = await _parts.GetByIdAsync(id);
        OnPropertyChanged(nameof(IsAdmin));
        History.Clear();
        if (Part is null)
        {
            Message = $"Запчастину з Id = {id} не знайдено";
            return;
        }
        foreach (var row in await _movements.GetHistoryAsync(id, 20))
            History.Add(row);
    }

    [RelayCommand]
    private Task ReceiptAsync() => OpenMovement(MovementKind.Receipt);

    [RelayCommand]
    private Task IssueAsync() => OpenMovement(MovementKind.Issue);

    private Task OpenMovement(MovementKind kind) =>
        Part is null ? Task.CompletedTask
            : _navigation.GoToAsync(Routes.Movement, new Dictionary<string, object> { ["Part"] = Part, ["Kind"] = kind });

    [RelayCommand]
    private async Task EditAsync()
    {
        if (Part is null) return;
        if (!_session.IsInRole(UserRole.Administrator))
        {
            await _dialog.AlertAsync("Доступ заборонено", "Редагувати довідник запчастин може лише адміністратор");
            return;
        }
        await _navigation.GoToAsync(Routes.PartEdit, new Dictionary<string, object> { ["Part"] = Part });
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (Part is null) return;
        if (!_session.IsInRole(UserRole.Administrator))
        {
            _logger.LogWarning("Відмова в доступі: {Login} намагався видалити {Article}", _session.Current?.Login, Part.Article);
            await _dialog.AlertAsync("Доступ заборонено", "Видалення позиції складу доступне лише адміністратору");
            return;
        }
        if (Part.Quantity > 0)
        {
            await _dialog.AlertAsync("Видалення неможливе", $"На складі ще є {Part.QuantityText}. Спочатку видайте або спишіть залишок.");
            return;
        }
        if (!await _dialog.ConfirmAsync("Видалення позиції", $"Видалити «{Part.Name}» з довідника?", "Видалити", "Скасувати"))
            return;
        await _parts.DeleteAsync(Part);
        await _navigation.GoBackAsync();
    }

    // фото позиції може оновити і комірник, і адміністратор
    [RelayCommand]
    private Task TakePhotoAsync() => UpdatePhotoAsync(() => _photos.CaptureAsync(Part!.Article));

    [RelayCommand]
    private Task PickPhotoAsync() => UpdatePhotoAsync(() => _photos.PickAsync(Part!.Article));

    private async Task UpdatePhotoAsync(Func<Task<PhotoResult>> action)
    {
        if (Part is null) return;
        IsBusy = true;
        try
        {
            var result = await action();
            if (result.Success)
            {
                Part.PhotoPath = result.Path;
                await _parts.SaveAsync(Part);
                await LoadAsync(Part.Id);
                Message = "Фото позиції оновлено";
            }
            else
            {
                Message = result.Cancelled ? "Зйомку скасовано" : result.Error!;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task BackAsync() => _navigation.GoBackAsync();
}
