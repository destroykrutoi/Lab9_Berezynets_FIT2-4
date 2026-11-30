using Microsoft.Extensions.Logging;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Media;

namespace RailwayErp.App.Services;

// ---------------------------------------------------------------------------------------------
// Дозволи під час виконання
// ---------------------------------------------------------------------------------------------
public class PermissionService : IPermissionService
{
    private readonly ILogger<PermissionService> _logger;

    public PermissionService(ILogger<PermissionService> logger) => _logger = logger;

    // дозвіл ядра → конкретний тип дозволу MAUI
    public Task<bool> EnsureAsync(DevicePermission permission, string rationale) => permission switch
    {
        DevicePermission.Camera => EnsureAsync<Permissions.Camera>(rationale),
        _ => EnsureAsync<Permissions.LocationWhenInUse>(rationale)
    };

    private async Task<bool> EnsureAsync<TPermission>(string rationale) where TPermission : Permissions.BasePermission, new()
    {
        var name = typeof(TPermission).Name;
        var status = await Permissions.CheckStatusAsync<TPermission>();
        if (status == PermissionStatus.Granted) return true;

        // Android: користувач уже відмовляв — спочатку пояснюємо, навіщо дозвіл
        if (Permissions.ShouldShowRationale<TPermission>())
        {
            _logger.LogInformation("Показано пояснення (rationale) для дозволу {Permission}", name);
            await Shell.Current.DisplayAlert("Потрібен дозвіл", rationale, "OK");
        }

        status = await Permissions.RequestAsync<TPermission>();
        if (status == PermissionStatus.Granted)
        {
            _logger.LogInformation("Дозвіл {Permission} надано", name);
            return true;
        }

        _logger.LogWarning("Дозвіл {Permission} не надано: {Status}", name, status);
        return false;
    }

    public void OpenAppSettings() => AppInfo.Current.ShowSettingsUI();
}

// ---------------------------------------------------------------------------------------------
// Камера та галерея
// ---------------------------------------------------------------------------------------------
public class PhotoService : IPhotoService
{
    private readonly IMediaPicker _picker;
    private readonly IPermissionService _permissions;
    private readonly ILogger<PhotoService> _logger;

    public PhotoService(IMediaPicker picker, IPermissionService permissions, ILogger<PhotoService> logger)
    {
        _picker = picker;
        _permissions = permissions;
        _logger = logger;
    }

    public static string PhotoDirectory => Path.Combine(FileSystem.AppDataDirectory, "photos");

    public bool IsCaptureSupported => _picker.IsCaptureSupported;

    public async Task<PhotoResult> CaptureAsync(string wagonNumber)
    {
        if (!_picker.IsCaptureSupported)
        {
            _logger.LogWarning("Камера недоступна на цьому пристрої (IsCaptureSupported = false)");
            return new PhotoResult(null, "Камера на цьому пристрої недоступна. Оберіть фото з галереї.");
        }
        if (!await _permissions.EnsureAsync(DevicePermission.Camera, "Дозвіл на камеру потрібен, щоб сфотографувати позицію складу"))
            return new PhotoResult(null, "Немає дозволу на камеру. Надайте його в налаштуваннях застосунку.");

        try
        {
            var photo = await _picker.CapturePhotoAsync(new MediaPickerOptions { Title = $"Позиція {wagonNumber}" });
            return await CopyAsync(photo, wagonNumber, "камера");
        }
        catch (FeatureNotSupportedException ex)
        {
            _logger.LogWarning(ex, "Зйомка не підтримується на цьому пристрої");
            return new PhotoResult(null, "Зйомка камерою не підтримується на цьому пристрої. Оберіть фото з галереї.");
        }
        catch (PermissionException ex)
        {
            _logger.LogWarning(ex, "Відмова в доступі до камери під час зйомки");
            return new PhotoResult(null, "Немає доступу до камери.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка зйомки фото дефекту");
            return new PhotoResult(null, "Не вдалося зробити фото — деталі в журналі.");
        }
    }

    public async Task<PhotoResult> PickAsync(string wagonNumber)
    {
        try
        {
            var photo = await _picker.PickPhotoAsync(new MediaPickerOptions { Title = "Фото позиції" });
            return await CopyAsync(photo, wagonNumber, "галерея");
        }
        catch (PermissionException ex)
        {
            _logger.LogWarning(ex, "Відмова в доступі до галереї");
            return new PhotoResult(null, "Немає доступу до галереї.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка вибору фото з галереї");
            return new PhotoResult(null, "Не вдалося обрати фото — деталі в журналі.");
        }
    }

    // файл копіюється в каталог застосунку; у БД потрапляє лише шлях
    private async Task<PhotoResult> CopyAsync(FileResult? photo, string wagonNumber, string source)
    {
        if (photo is null)
        {
            _logger.LogInformation("Користувач скасував отримання фото ({Source})", source);
            return new PhotoResult(null, null, Cancelled: true);
        }

        Directory.CreateDirectory(PhotoDirectory);
        var ext = Path.GetExtension(photo.FileName);
        if (string.IsNullOrEmpty(ext)) ext = ".jpg";
        var safeNumber = string.Concat(wagonNumber.Where(char.IsLetterOrDigit));
        var target = Path.Combine(PhotoDirectory, $"part_{safeNumber}_{DateTime.Now:yyyyMMdd_HHmmss}{ext}");

        await using (var src = await photo.OpenReadAsync())
        await using (var dst = File.Create(target))
            await src.CopyToAsync(dst);

        _logger.LogInformation("Фото позиції ({Source}) збережено: {File}, {Size} КБ",
            source, Path.GetFileName(target), new FileInfo(target).Length / 1024);
        return new PhotoResult(target, null);
    }
}

// ---------------------------------------------------------------------------------------------
// Акселерометр: струшування
// ---------------------------------------------------------------------------------------------
public class ShakeDetector : IShakeDetector
{
    private readonly IAccelerometer _accelerometer;
    private readonly ILogger<ShakeDetector> _logger;

    public ShakeDetector(IAccelerometer accelerometer, ILogger<ShakeDetector> logger)
    {
        _accelerometer = accelerometer;
        _logger = logger;
    }

    public bool IsSupported => _accelerometer.IsSupported;
    public bool IsMonitoring => _accelerometer.IsMonitoring;
    public event EventHandler? Shaken;

    public void Start()
    {
        if (!_accelerometer.IsSupported || _accelerometer.IsMonitoring) return;
        _accelerometer.ShakeDetected += OnShakeDetected;
        _accelerometer.Start(SensorSpeed.Game);
        _logger.LogDebug("Акселерометр запущено (SensorSpeed.Game)");
    }

    public void Stop()
    {
        if (!_accelerometer.IsMonitoring) return;
        _accelerometer.ShakeDetected -= OnShakeDetected;
        _accelerometer.Stop();
        _logger.LogDebug("Акселерометр зупинено");
    }

    private void OnShakeDetected(object? sender, EventArgs e)
    {
        _logger.LogInformation("Виявлено струшування пристрою");
        Shaken?.Invoke(this, EventArgs.Empty);
    }
}
