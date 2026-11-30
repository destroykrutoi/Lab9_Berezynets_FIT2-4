namespace RailwayErp.Core.Tests;

public class InlineMainThread : IMainThreadDispatcher
{
    public void BeginInvoke(Action action) => action();
}

public class InMemorySecureStore : ISecureStoreService
{
    public Dictionary<string, string> Values { get; } = new();
    public Task<string?> GetAsync(string key) => Task.FromResult(Values.TryGetValue(key, out var v) ? v : null);
    public Task SetAsync(string key, string value) { Values[key] = value; return Task.CompletedTask; }
    public bool Remove(string key) => Values.Remove(key);
}

public class InMemorySettings : ISettingsService
{
    public Dictionary<string, string> Values { get; } = new();
    public string? Get(string key) => Values.TryGetValue(key, out var v) ? v : null;
    public void Set(string key, string value) => Values[key] = value;
    public void Remove(string key) => Values.Remove(key);
}

public static class LoggerMockExtensions
{
    public static void VerifyLogged<T>(this Mock<ILogger<T>> logger, LogLevel level, Times times) =>
        logger.Verify(l => l.Log(level, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
            (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()), times);
}

public static class TestData
{
    public static UserSession Session(UserRole role) =>
        new($"berezynets.{(role == UserRole.Administrator ? "admin" : "storekeeper")}",
            "Березинець Дмитро Дмитрович", role, DateTimeOffset.UtcNow.AddHours(1), AuthMethod.Password);

    public static Mock<ISessionService> SessionAs(UserRole role)
    {
        var mock = new Mock<ISessionService>();
        mock.Setup(s => s.Current).Returns(Session(role));
        mock.Setup(s => s.CurrentRole).Returns(role);
        mock.Setup(s => s.IsAuthenticated).Returns(true);
        mock.Setup(s => s.IsInRole(It.IsAny<UserRole>())).Returns<UserRole>(r => r == role);
        return mock;
    }

    public static SparePart Pads(int qty = 40) => new()
    {
        Id = 1, Article = "ЛК-ГС-0142", Name = "Гальмівна колодка чавунна", Category = "Гальмівна система",
        Unit = "шт", Quantity = qty, MinQuantity = 20, StorageCell = "A-01-3", PurchasePrice = "1250.50"
    };

    public static SparePart Brushes() => new()
    {
        Id = 2, Article = "ЛК-ЕО-0217", Name = "Щітка тягового двигуна ЕК-4", Category = "Електрообладнання",
        Unit = "шт", Quantity = 6, MinQuantity = 12, StorageCell = "B-02-1", PurchasePrice = "860"
    };

    public static string Jwt(string login, string role, DateTimeOffset expires)
    {
        static string B64(string s) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var payload = $"{{\"sub\":\"{login}\",\"name\":\"Березинець Дмитро Дмитрович\",\"role\":\"{role}\",\"exp\":{expires.ToUnixTimeSeconds()}}}";
        return $"{B64("{\"alg\":\"HS256\"}")}.{B64(payload)}.signature";
    }
}
