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
        if (!await _permissions.EnsureAsync(DevicePermission.Camera, "Дозвіл на камеру потрібен для фотофіксації дефекту вагона"))
            return new PhotoResult(null, "Немає дозволу на камеру. Надайте його в налаштуваннях застосунку.");

        try
        {
            var photo = await _picker.CapturePhotoAsync(new MediaPickerOptions { Title = $"Дефект вагона {wagonNumber}" });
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
            var photo = await _picker.PickPhotoAsync(new MediaPickerOptions { Title = "Фото дефекту" });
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
        var target = Path.Combine(PhotoDirectory, $"wagon_{safeNumber}_{DateTime.Now:yyyyMMdd_HHmmss}{ext}");

        await using (var src = await photo.OpenReadAsync())
        await using (var dst = File.Create(target))
            await src.CopyToAsync(dst);

        _logger.LogInformation("Фото дефекту ({Source}) збережено: {File}, {Size} КБ",
            source, Path.GetFileName(target), new FileInfo(target).Length / 1024);
        return new PhotoResult(target, null);
    }
}

// ---------------------------------------------------------------------------------------------
// Геолокація
// ---------------------------------------------------------------------------------------------
public class DeviceLocationService : IDeviceLocationService
{
    private readonly IGeolocation _geolocation;
    private readonly IPermissionService _permissions;
    private readonly ILogger<DeviceLocationService> _logger;

    public DeviceLocationService(IGeolocation geolocation, IPermissionService permissions,
        ILogger<DeviceLocationService> logger)
    {
        _geolocation = geolocation;
        _permissions = permissions;
        _logger = logger;
    }

    public async Task<LocationResult> GetCurrentAsync(CancellationToken ct = default)
    {
        if (!await _permissions.EnsureAsync(DevicePermission.LocationWhenInUse, 
                "Дозвіл на геолокацію потрібен, щоб зафіксувати місце огляду вагона"))
            return new LocationResult(null, "Немає дозволу на геолокацію. Акт можна зберегти без координат " +
                                            "або надати дозвіл у налаштуваннях.");
        try
        {
            var request = new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10));
            // свіжий запит; якщо він нічого не дав — останнє відоме місце
            var location = await _geolocation.GetLocationAsync(request, ct)
                           ?? await _geolocation.GetLastKnownLocationAsync();
            if (location is null)
            {
                _logger.LogWarning("Геолокація не повернула координат");
                return new LocationResult(null, "Не вдалося визначити місцеперебування. Спробуйте ще раз.");
            }
            _logger.LogInformation("Місцеперебування визначено, точність {Accuracy} м", location.Accuracy);
            return new LocationResult(new GeoPoint(location.Latitude, location.Longitude, location.Accuracy), null);
        }
        catch (FeatureNotEnabledException ex)
        {
            _logger.LogWarning(ex, "Служба визначення місцеперебування вимкнена");
            return new LocationResult(null, "Геолокацію (GPS) вимкнено в налаштуваннях пристрою.");
        }
        catch (FeatureNotSupportedException ex)
        {
            _logger.LogWarning(ex, "Геолокація не підтримується на цьому пристрої");
            return new LocationResult(null, "Пристрій не підтримує визначення місцеперебування.");
        }
        catch (PermissionException ex)
        {
            _logger.LogWarning(ex, "Відмова в доступі до геолокації");
            return new LocationResult(null, "Немає дозволу на геолокацію.");
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Визначення місцеперебування скасовано");
            return new LocationResult(null, "Визначення місцеперебування скасовано.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка визначення місцеперебування");
            return new LocationResult(null, "Не вдалося визначити місцеперебування — деталі в журналі.");
        }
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

// ---------------------------------------------------------------------------------------------
// Зовнішній застосунок карт (альтернатива елементу Map для Windows)
// ---------------------------------------------------------------------------------------------
public class MapLauncher : IMapLauncher
{
    private readonly IMap _map;
    private readonly ILogger<MapLauncher> _logger;

    public MapLauncher(IMap map, ILogger<MapLauncher> logger)
    {
        _map = map;
        _logger = logger;
    }

    public async Task<bool> OpenAsync(double latitude, double longitude, string name)
    {
        try
        {
            await _map.OpenAsync(latitude, longitude, new MapLaunchOptions { Name = name });
            _logger.LogInformation("Координати {Name} відкрито в зовнішньому застосунку карт", name);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не вдалося відкрити застосунок карт");
            return false;
        }
    }
}
