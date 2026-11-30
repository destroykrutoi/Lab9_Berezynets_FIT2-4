using System.Text.Json;

namespace RailwayErp.Core.Services;

// Чернетки незбережених форм: зберігаються при згортанні застосунку і відновлюються при наступному відкритті форми
public interface IDraftStore
{
    void Save<T>(string key, T draft);
    T? Load<T>(string key);
    void Clear(string key);
}

public class DraftStore : IDraftStore
{
    private const string Prefix = "draft_";
    private readonly ISettingsService _settings;

    public DraftStore(ISettingsService settings) => _settings = settings;

    public void Save<T>(string key, T draft) => _settings.Set(Prefix + key, JsonSerializer.Serialize(draft));

    public T? Load<T>(string key)
    {
        var json = _settings.Get(Prefix + key);
        if (string.IsNullOrEmpty(json)) return default;
        try
        {
            return JsonSerializer.Deserialize<T>(json);
        }
        catch (JsonException)
        {
            Clear(key);
            return default;
        }
    }

    public void Clear(string key) => _settings.Remove(Prefix + key);
}

// Маршрути Shell модуля (щоб ViewModel і тести не дублювали рядки)
public static class Routes
{
    public const string Login = "//login";
    public const string Parts = "//parts";
    public const string PartDetail = "partdetail";
    public const string PartEdit = "partedit";
    public const string Movement = "movement";
    public const string Inventory = "inventory";
    public const string Users = "users";
}
