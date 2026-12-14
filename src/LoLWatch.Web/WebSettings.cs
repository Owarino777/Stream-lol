using System.Security.Cryptography;
using System.Text;
using LoLWatch.Web.Relays;

namespace LoLWatch.Web;

public sealed class WebSettings
{
    public string AdminToken { get; }
    public string AgentToken { get; }
    public string PublishToken { get; }
    public string RiotKey { get; }
    public Uri Relay { get; }
    public RelayUrlTemplate? RelayTemplate { get; }
    public bool TestStreamOnly { get; }
    public bool LoadTestRoute { get; }

    public WebSettings(IConfiguration configuration)
    {
        AdminToken = Required(configuration, "ADMIN_TOKEN", 16);
        AgentToken = Required(configuration, "AGENT_TOKEN", 16);
        PublishToken = Required(configuration, "MEDIAMTX_PUBLISH_TOKEN", 16);
        TestStreamOnly = configuration.GetValue<bool>("TEST_STREAM_ONLY");
        // PDF infra 3, page 27: bounded local computation, only while measuring the HPA.
        LoadTestRoute = configuration.GetValue<bool>("LOAD_TEST_ROUTE");
        RiotKey = TestStreamOnly ? "" : Required(configuration, "RIOT_API_KEY", 1);
        RelayTemplate = configuration["RELAY_DISCOVERY"]?.Trim().ToLowerInvariant() switch
        {
            null or "" or "static" => null,
            "kubernetes" => new RelayUrlTemplate(configuration["RELAY_URL_TEMPLATE"]),
            _ => throw new InvalidOperationException("RELAY_DISCOVERY doit valoir static ou kubernetes.")
        };
        var staticUrl = RelayTemplate is null ? configuration["MEDIAMTX_PUBLIC_URL"] : null;
        Relay = new Uri(staticUrl ?? "http://127.0.0.1:8889");
        if (Relay.Scheme is not ("http" or "https") || Relay.UserInfo.Length != 0
            || Relay.Query.Length != 0 || Relay.Fragment.Length != 0 || Relay.AbsolutePath != "/")
            throw new InvalidOperationException("MEDIAMTX_PUBLIC_URL doit être une origine HTTP(S), sans chemin ni identifiants.");
        if (Matches(AdminToken, AgentToken) || Matches(AdminToken, PublishToken) || Matches(AgentToken, PublishToken))
            throw new InvalidOperationException("Les trois clés d'accès doivent être différentes.");
    }

    public static bool Matches(string? value, string expected) => value is not null && value.Length <= 1024
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(value)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    private static string Required(IConfiguration config, string name, int minimum)
    {
        var value = config[name];
        if (string.IsNullOrWhiteSpace(value) || value.Length < minimum || value.Length > 256
            || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
            throw new InvalidOperationException($"Variable {name} absente ou invalide : minimum {minimum} caractères, lettres/chiffres/tirets/underscores.");
        return value;
    }
}
