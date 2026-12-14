using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LoLWatch.Core.Application;
using LoLWatch.Web.Relays;
using LoLWatch.Web.Sessions;

namespace LoLWatch.Web;

public sealed class WebSettings
{
    public string AdminToken { get; }
    public string AgentToken { get; }
    private string? GuestAgentToken { get; }
    private DateTimeOffset? GuestAgentExpiresAt { get; }
    public string PublishToken { get; }
    public string RiotKey { get; }
    public Uri Relay { get; }
    public RelayUrlTemplate? RelayTemplate { get; }
    public bool TestStreamOnly { get; }
    public bool LoadTestRoute { get; }
    public int MaxActiveSessions { get; } = SessionStore.DefaultMaxActiveSessions;

    public WebSettings(IConfiguration configuration)
    {
        AdminToken = Required(configuration, "ADMIN_TOKEN", 16);
        AgentToken = Required(configuration, "AGENT_TOKEN", 16);
        PublishToken = Required(configuration, "MEDIAMTX_PUBLISH_TOKEN", 16);
        TestStreamOnly = configuration.GetValue<bool>("TEST_STREAM_ONLY");
        // PDF infra 3, page 27: bounded local computation, only while measuring the HPA.
        LoadTestRoute = configuration.GetValue<bool>("LOAD_TEST_ROUTE");
        if (configuration["MAX_ACTIVE_SESSIONS"] is { } rawLimit)
        {
            if (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out var limit)
                || !SessionStore.IsValidCapacity(limit))
                throw new InvalidOperationException("MAX_ACTIVE_SESSIONS doit être un entier de 1 à 50.");
            MaxActiveSessions = limit;
        }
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

        // A missing or incomplete optional Secret grants no guest access.
        var expiry = configuration["GUEST_AGENT_EXPIRES_AT"];
        if (string.IsNullOrWhiteSpace(configuration["GUEST_AGENT_TOKEN"]) || string.IsNullOrWhiteSpace(expiry)) return;
        GuestAgentToken = Required(configuration, "GUEST_AGENT_TOKEN", 16);
        if (Matches(GuestAgentToken, AgentToken) || Matches(GuestAgentToken, AdminToken) || Matches(GuestAgentToken, PublishToken))
            throw new InvalidOperationException("La clé invitée doit être différente des autres clés d'accès.");
        if (!GuestAccess.TryParseExpiry(expiry, out var expiresAt))
            throw new InvalidOperationException("GUEST_AGENT_EXPIRES_AT doit être une date UTC au format ISO 8601.");
        GuestAgentExpiresAt = expiresAt;
    }

    internal bool TryAuthenticateAgent(string? token, out DateTimeOffset? expiresAt)
    {
        var owner = Matches(token, AgentToken);
        expiresAt = GuestAgentToken is { } guest && Matches(token, guest) ? GuestAgentExpiresAt : null;
        return owner || expiresAt.HasValue;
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
