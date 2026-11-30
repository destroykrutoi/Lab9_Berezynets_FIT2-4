using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;

namespace RailwayErp.Core.Services;

public interface IServerConfig
{
    string BaseUrl { get; }
    // діагностичний режим: запити йдуть на порт 7086, де сервер має підмінений сертифікат (модель MITM)
    bool UseMitmServer { get; set; }
}

public class ServerConfig : IServerConfig
{
    public const string TrustedUrl = "https://localhost:7085/";
    public const string MitmUrl = "https://localhost:7086/";

    public string BaseUrl => UseMitmServer ? MitmUrl : TrustedUrl;
    public bool UseMitmServer { get; set; }
}

// Сертифікат не відповідає закріпленому (pinned) ключу — з'єднання розірвано до передачі даних
public class CertificatePinningException : Exception
{
    public CertificatePinningException(string actualPin, Exception inner)
        : base($"Сертифікат сервера не збігається з очікуваним (отримано pin {actualPin})", inner) => ActualPin = actualPin;

    public string ActualPin { get; }
}

public interface IPinnedHttpClientFactory
{
    HttpClient Client { get; }
    string? LastRejectedPin { get; }
}

// HttpClient із перевіркою сертифіката сервера (certificate pinning).
// Порівнюється SHA-256 від публічного ключа (SubjectPublicKeyInfo), а не весь сертифікат:
// так pin залишається дійсним і після перевипуску сертифіката з тим самим ключем.
public class PinnedHttpClientFactory : IPinnedHttpClientFactory
{
    // pin сертифіката RailwayErp.StubApi (виводиться сервером під час запуску)
    public static readonly IReadOnlySet<string> ExpectedPins = new HashSet<string>
    {
        "ULfcW24WtoSFWm94Ifdk5TK12lyzzdFktxkScl6l4i8="
    };

    private readonly ILogger<PinnedHttpClientFactory> _logger;

    public PinnedHttpClientFactory(ILogger<PinnedHttpClientFactory> logger)
    {
        _logger = logger;
        var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = ValidateCertificate };
        Client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
    }

    public HttpClient Client { get; }

    public string? LastRejectedPin { get; private set; }

    public static string GetPin(X509Certificate2 cert) =>
        Convert.ToBase64String(SHA256.HashData(cert.PublicKey.ExportSubjectPublicKeyInfo()));

    private bool ValidateCertificate(HttpRequestMessage request, X509Certificate2? cert, X509Chain? chain, SslPolicyErrors errors)
    {
        if (cert is null) return false;

        // ім'я сервера має збігатися з сертифікатом у будь-якому разі
        if (errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch))
        {
            _logger.LogError("TLS: ім'я сервера {Host} не збігається з сертифікатом {Subject}", request.RequestUri?.Host, cert.Subject);
            return false;
        }

        // сертифікат самопідписаний, тому довіра до ланцюжка (CA) не враховується —
        // довіряємо лише конкретному ключу, закріпленому в застосунку
        var pin = GetPin(cert);
        if (ExpectedPins.Contains(pin))
        {
            LastRejectedPin = null;
            _logger.LogDebug("TLS: сертифікат {Host}:{Port} перевірено, pin збігається", request.RequestUri?.Host, request.RequestUri?.Port);
            return true;
        }

        LastRejectedPin = pin;
        _logger.LogError("TLS: сертифікат {Host}:{Port} відхилено — pin {Pin} не збігається з очікуваним (можлива атака MITM)",
            request.RequestUri?.Host, request.RequestUri?.Port, pin);
        return false;
    }
}
