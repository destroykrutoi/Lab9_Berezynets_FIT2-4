using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.Services;

public interface ISyncQueue
{
    Task EnqueueAsync(string operation, string entityType, int entityId, object payload);
    Task<List<SyncQueueItem>> GetPendingAsync();
    event EventHandler? QueueChanged;
}

public interface ISyncService
{
    Task<SyncResult> SyncAsync();
}

public record SyncResult(int Sent, int Left, string Message, int Conflicts = 0);

// Черга офлайн-змін у таблиці SyncQueue
public class SyncQueue : ISyncQueue
{
    private readonly AppDatabase _database;
    private readonly IAppStateService _state;

    public SyncQueue(AppDatabase database, IAppStateService state)
    {
        _database = database;
        _state = state;
    }

    public event EventHandler? QueueChanged;

    public async Task EnqueueAsync(string operation, string entityType, int entityId, object payload)
    {
        var db = await _database.GetConnectionAsync();
        await db.InsertAsync(new SyncQueueItem
        {
            EntityType = entityType,
            EntityId = entityId,
            Operation = operation,
            PayloadJson = JsonSerializer.Serialize(payload),
            CreatedAt = DateTime.Now
        });
        _state.Log($"SyncQueue: додано {operation} для {entityType} Id = {entityId}", LogLevel.Debug);
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<List<SyncQueueItem>> GetPendingAsync()
    {
        var db = await _database.GetConnectionAsync();
        return await db.Table<SyncQueueItem>().OrderBy(i => i.Id).ToListAsync();
    }

    internal async Task RemoveAsync(SyncQueueItem item)
    {
        var db = await _database.GetConnectionAsync();
        await db.DeleteAsync(item);
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    internal async Task MarkFailedAsync(SyncQueueItem item)
    {
        var db = await _database.GetConnectionAsync();
        item.Attempts++;
        await db.UpdateAsync(item);
    }
}

// Синхронізація: послідовно відправляє чергу на REST API.
// Стратегія конфліктів для запчастин — «перемагає останній запис» (last write wins) за UpdatedAt;
// надходження й видачі лише додаються, тому конфліктувати не можуть.
public class SyncService : ISyncService
{
    public const string ServerUrl = ServerConfig.TrustedUrl;

    private static readonly Dictionary<string, string> Resources = new()
    {
        [nameof(SparePart)] = "api/parts",
        [nameof(StockReceipt)] = "api/receipts",
        [nameof(StockIssue)] = "api/issues"
    };

    private readonly SyncQueue _queue;
    private readonly INetworkService _network;
    private readonly ISessionService _session;
    private readonly IAuthService _auth;
    private readonly ILogger<SyncService> _logger;
    private readonly HttpClient _http; // HttpClient із перевіркою сертифіката сервера
    private readonly SemaphoreSlim _lock = new(1, 1);

    public SyncService(ISyncQueue queue, INetworkService network, ISessionService session, IAuthService auth,
        IPinnedHttpClientFactory httpFactory, ILogger<SyncService> logger)
    {
        _queue = (SyncQueue)queue;
        _network = network;
        _session = session;
        _auth = auth;
        _http = httpFactory.Client;
        _logger = logger;
        // синхронізація запускається автоматично при появі з'єднання
        _network.StatusChanged += async (_, online) =>
        {
            if (!online) return;
            try { await SyncAsync(); }
            catch (Exception ex) { _logger.LogError(ex, "Помилка автоматичної синхронізації"); }
        };
    }

    public async Task<SyncResult> SyncAsync()
    {
        var waiting = (await _queue.GetPendingAsync()).Count;
        if (!_network.IsOnline)
        {
            _logger.LogWarning("Синхронізацію відкладено: немає з'єднання, у черзі {Pending} змін", waiting);
            return new SyncResult(0, waiting, $"Офлайн: {waiting} змін чекають у черзі");
        }
        if (!_session.IsAuthenticated)
        {
            _logger.LogWarning("Синхронізацію пропущено: користувач не автентифікований, у черзі {Pending} змін", waiting);
            return new SyncResult(0, waiting, "Синхронізація можлива лише після входу");
        }
        var token = await _auth.GetTokenAsync() ?? string.Empty;

        await _lock.WaitAsync();
        try
        {
            var sent = 0;
            var conflicts = 0;
            foreach (var item in await _queue.GetPendingAsync())
            {
                try
                {
                    using var response = await _http.SendAsync(CreateRequest(item, token));
                    if (response.IsSuccessStatusCode || (item.Operation == "Delete" && response.StatusCode == HttpStatusCode.NotFound))
                    {
                        if (await IsRejectedAsOutdated(response))
                        {
                            conflicts++;
                            _logger.LogWarning("Sync: конфлікт {EntityType} Id = {EntityId} — на сервері новіша версія, залишено серверну (last write wins)",
                                item.EntityType, item.EntityId);
                        }
                        await _queue.RemoveAsync(item);
                        sent++;
                        _logger.LogInformation("Sync: {Operation} {EntityType} Id = {EntityId} → {StatusCode}",
                            item.Operation, item.EntityType, item.EntityId, (int)response.StatusCode);
                    }
                    else
                    {
                        await _queue.MarkFailedAsync(item);
                        _logger.LogWarning("Sync: сервер відповів {StatusCode} на {Operation} {EntityType} Id = {EntityId}, синхронізацію зупинено",
                            (int)response.StatusCode, item.Operation, item.EntityType, item.EntityId);
                        break;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    await _queue.MarkFailedAsync(item);
                    _logger.LogError(ex, "Sync: сервер {ServerUrl} недоступний, зміни залишаються в черзі (спроба {Attempt})",
                        ServerUrl, item.Attempts);
                    break;
                }
            }

            var left = (await _queue.GetPendingAsync()).Count;
            var message = $"Відправлено: {sent}, у черзі: {left}" + (conflicts > 0 ? $", конфліктів: {conflicts}" : string.Empty);
            return new SyncResult(sent, left, message, conflicts);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task<bool> IsRejectedAsOutdated(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentLength is 0 or null && response.StatusCode == HttpStatusCode.NoContent) return false;
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('{')) return false;
        return JsonNode.Parse(text)?["applied"]?.GetValue<bool>() == false;
    }

    internal static HttpRequestMessage CreateRequest(SyncQueueItem item, string token)
    {
        var resource = Resources.TryGetValue(item.EntityType, out var r) ? r : throw new InvalidOperationException(item.EntityType);
        var (method, path) = item.Operation switch
        {
            "Insert" => (HttpMethod.Post, resource),
            "Update" => (HttpMethod.Put, $"{resource}/{item.EntityId}"),
            "Delete" => (HttpMethod.Delete, $"{resource}/{item.EntityId}"),
            _ => throw new InvalidOperationException(item.Operation)
        };
        var request = new HttpRequestMessage(method, ServerUrl + path);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        if (method != HttpMethod.Delete)
            request.Content = new StringContent(item.PayloadJson, Encoding.UTF8, "application/json");
        return request;
    }
}
