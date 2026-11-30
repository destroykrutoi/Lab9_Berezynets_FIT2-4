using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Локальний заглушковий REST API: автентифікація (JWT), ролі та синхронізація маршрутів.
// Працює лише по HTTPS із власним (самопідписаним) сертифікатом, відбиток ключа якого «зашитий» у клієнт.
Console.OutputEncoding = Encoding.UTF8;

const string CertPassword = "lab6-stub";
const int TrustedPort = 7085;   // справжній сервер
const int MitmPort = 7086;      // модель «людини посередині»: той самий API, але інший сертифікат
var tokenLifetime = TimeSpan.FromHours(8);

var certDir = Path.Combine(AppContext.BaseDirectory, "certs");
var serverCert = new X509Certificate2(Path.Combine(certDir, "stubapi.pfx"), CertPassword);
var mitmCert = new X509Certificate2(Path.Combine(certDir, "mitm.pfx"), CertPassword);

// секрет підпису токенів створюється один раз і лежить поруч зі збіркою (не потрапляє в репозиторій)
var secretPath = Path.Combine(certDir, "jwt.key");
if (!File.Exists(secretPath))
    File.WriteAllBytes(secretPath, RandomNumberGenerator.GetBytes(32));
var jwtSecret = File.ReadAllBytes(secretPath);

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k =>
{
    k.ListenLocalhost(TrustedPort, o => o.UseHttps(serverCert));
    k.ListenLocalhost(MitmPort, o => o.UseHttps(mitmCert));
});
var app = builder.Build();

void Log(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {text}");

// ---------- облікові записи (паролі зберігаються лише як PBKDF2-хеші) ----------
var users = new Dictionary<string, UserAccount>(StringComparer.OrdinalIgnoreCase)
{
    ["berezynets.admin"] = UserAccount.Create("berezynets.admin", "Березинець Дмитро Дмитрович", "Administrator", "Admin#2026"),
    ["berezynets.storekeeper"] = UserAccount.Create("berezynets.storekeeper", "Березинець Дмитро Дмитрович", "Storekeeper", "Store#2026"),
};

// ---------- JWT (HS256) без сторонніх бібліотек ----------
string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
byte[] FromB64(string s)
{
    s = s.Replace('-', '+').Replace('_', '/');
    return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
}

string IssueToken(UserAccount u, DateTimeOffset expires)
{
    var header = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
    var payload = B64(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
    {
        ["sub"] = u.Login,
        ["name"] = u.DisplayName,
        ["role"] = u.Role,
        ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        ["exp"] = expires.ToUnixTimeSeconds(),
        ["iss"] = "RailwayErp.StubApi"
    }));
    var signature = B64(HMACSHA256.HashData(jwtSecret, Encoding.ASCII.GetBytes($"{header}.{payload}")));
    return $"{header}.{payload}.{signature}";
}

// перевірка підпису й терміну дії; роль береться з claim «role» токена
ClaimsPrincipal? ValidateToken(HttpRequest request)
{
    var auth = request.Headers.Authorization.ToString();
    if (!auth.StartsWith("Bearer ")) return null;
    var parts = auth["Bearer ".Length..].Split('.');
    if (parts.Length != 3) return null;
    try
    {
        var expected = HMACSHA256.HashData(jwtSecret, Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));
        if (!CryptographicOperations.FixedTimeEquals(expected, FromB64(parts[2]))) return null;

        var claims = JsonNode.Parse(FromB64(parts[1]))!;
        if (DateTimeOffset.FromUnixTimeSeconds((long)claims["exp"]!) < DateTimeOffset.UtcNow) return null;
        return new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, claims["sub"]!.ToString()),
            new Claim(ClaimTypes.Role, claims["role"]!.ToString())
        }, "Bearer"));
    }
    catch (FormatException)
    {
        return null;
    }
}

string Port(HttpContext ctx) => ctx.Connection.LocalPort == MitmPort ? " [порт 7086, підмінений сертифікат]" : "";

// ---------- автентифікація ----------
app.MapPost("/api/auth/login", (LoginRequest body, HttpContext ctx) =>
{
    if (!users.TryGetValue(body.Login ?? "", out var user) || !user.Verify(body.Password ?? ""))
    {
        Log($"POST   /api/auth/login  «{body.Login}» → 401 Unauthorized{Port(ctx)}");
        return Results.Unauthorized();
    }
    var expires = DateTimeOffset.UtcNow.Add(tokenLifetime);
    user.LastLogin = DateTime.Now;
    Log($"POST   /api/auth/login  «{user.Login}» роль {user.Role} → 200 OK, токен до {expires.ToLocalTime():HH:mm}{Port(ctx)}");
    return Results.Ok(new { accessToken = IssueToken(user, expires), expiresAt = expires, role = user.Role, displayName = user.DisplayName });
});

app.MapGet("/api/auth/me", (HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null)
    {
        Log("GET    /api/auth/me → 401 (токен недійсний або прострочений)");
        return Results.Unauthorized();
    }
    var user = users[principal.Identity!.Name!];
    user.LastLogin = DateTime.Now;
    Log($"GET    /api/auth/me «{user.Login}» роль {user.Role} → 200 OK (токен дійсний)");
    return Results.Ok(new { login = user.Login, displayName = user.DisplayName, role = user.Role });
});

// ---------- керування користувачами — лише для ролі Administrator ----------
app.MapGet("/api/users", (HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    if (!principal.IsInRole("Administrator"))
    {
        Log($"GET    /api/users «{principal.Identity!.Name}» → 403 Forbidden (потрібна роль Administrator)");
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    Log($"GET    /api/users «{principal.Identity!.Name}» → 200 OK, облікових записів: {users.Count}");
    return Results.Ok(users.Values.Select(u => new { u.Login, u.DisplayName, u.Role, u.LastLogin }));
});

// ---------- склад запасних частин (лабораторна робота № 9) ----------
var parts = new ConcurrentDictionary<int, JsonObject>();
var receipts = new ConcurrentDictionary<int, JsonObject>();
var issues = new ConcurrentDictionary<int, JsonObject>();

// Стратегія вирішення конфліктів для запчастин: перемагає останній запис (last write wins) за полем UpdatedAt
bool IsNewer(JsonObject incoming, JsonObject? stored) =>
    stored is null ||
    DateTime.Parse(incoming["UpdatedAt"]!.ToString()) >= DateTime.Parse(stored["UpdatedAt"]!.ToString());

app.MapGet("/api/parts", (HttpContext ctx) =>
{
    if (ValidateToken(ctx.Request) is null) return Results.Unauthorized();
    Log($"GET    /api/parts → {parts.Count} позицій");
    return Results.Ok(parts.Values.OrderBy(r => (int)r["Id"]!));
});

app.MapPost("/api/parts", (JsonObject part, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    var id = (int)part["Id"]!;
    parts[id] = part;
    Log($"POST   /api/parts   Id={id} {part["Article"]} «{part["Name"]}» ({principal.Identity!.Name}) → 201 Created");
    return Results.Created($"/api/parts/{id}", part);
});

app.MapPut("/api/parts/{id:int}", (int id, JsonObject part, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    parts.TryGetValue(id, out var stored);
    if (!IsNewer(part, stored))
    {
        Log($"PUT    /api/parts/{id} → конфлікт: на сервері новіша версія, залишено серверну (last write wins)");
        return Results.Ok(new { applied = false });
    }
    parts[id] = part;
    Log($"PUT    /api/parts/{id} {part["Article"]} залишок {part["Quantity"]} ({principal.Identity!.Name}) → 200 OK");
    return Results.Ok(new { applied = true });
});

// видалення позиції довідника — лише адміністратор (перевірка на сервері, незалежно від клієнта)
app.MapDelete("/api/parts/{id:int}", (int id, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    if (!principal.IsInRole("Administrator"))
    {
        Log($"DELETE /api/parts/{id} «{principal.Identity!.Name}» → 403 Forbidden (потрібна роль Administrator)");
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    var removed = parts.TryRemove(id, out _);
    Log($"DELETE /api/parts/{id} ({principal.Identity!.Name}) → {(removed ? "204 No Content" : "404 Not Found")}");
    return removed ? Results.NoContent() : Results.NotFound();
});

// надходження й видачі лише додаються (append-only), тому конфліктів не мають
app.MapPost("/api/receipts", (JsonObject r, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    receipts[(int)r["Id"]!] = r;
    Log($"POST   /api/receipts Id={r["Id"]} позиція {r["SparePartId"]} +{r["Quantity"]}, накладна {r["DocumentNumber"]} ({principal.Identity!.Name}) → 201");
    return Results.Created($"/api/receipts/{r["Id"]}", r);
});

app.MapPost("/api/issues", (JsonObject r, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    issues[(int)r["Id"]!] = r;
    Log($"POST   /api/issues   Id={r["Id"]} позиція {r["SparePartId"]} −{r["Quantity"]} → {r["IssuedTo"]} ({principal.Identity!.Name}) → 201");
    return Results.Created($"/api/issues/{r["Id"]}", r);
});
static string Pin(X509Certificate2 c) =>
    Convert.ToBase64String(SHA256.HashData(c.PublicKey.ExportSubjectPublicKeyInfo()));

Log($"RailwayErp.StubApi запущено: https://localhost:{TrustedPort}");
Log($"  сертифікат {serverCert.GetNameInfo(X509NameType.SimpleName, false)}, самопідписаний, діє до {serverCert.NotAfter:dd.MM.yyyy}");
Log($"  pin (SHA-256 публічного ключа): {Pin(serverCert)}");
Log($"Модель MITM: https://localhost:{MitmPort}, pin підміненого сертифіката: {Pin(mitmCert)}");
app.Run();

record LoginRequest(string? Login, string? Password);

class UserAccount
{
    public string Login { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Role { get; init; } = "";
    public DateTime? LastLogin { get; set; }
    private byte[] _salt = [];
    private byte[] _hash = [];

    public static UserAccount Create(string login, string name, string role, string password)
    {
        var u = new UserAccount { Login = login, DisplayName = name, Role = role };
        u._salt = RandomNumberGenerator.GetBytes(16);
        u._hash = Rfc2898DeriveBytes.Pbkdf2(password, u._salt, 100_000, HashAlgorithmName.SHA256, 32);
        return u;
    }

    public bool Verify(string password) =>
        CryptographicOperations.FixedTimeEquals(_hash,
            Rfc2898DeriveBytes.Pbkdf2(password, _salt, 100_000, HashAlgorithmName.SHA256, 32));
}
