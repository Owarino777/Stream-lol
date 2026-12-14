using System.Buffers.Text;
using System.Text.Json;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

internal sealed class AccessCode
{
    internal const int MaximumLength = 2048;
    private const string LegacyPrefix = "LOLWATCH1-";
    private const string GuestPrefix = "LOLWATCH2-";

    private AccessCode(Uri server, string agentToken, string publishToken, DateTimeOffset? expiresAt)
    {
        Server = server;
        AgentToken = agentToken;
        PublishToken = publishToken;
        ExpiresAt = expiresAt;
    }

    public Uri Server { get; }
    public string AgentToken { get; }
    public string PublishToken { get; }
    public DateTimeOffset? ExpiresAt { get; }

    public static AccessCode Parse(string code)
    {
        var guest = code.StartsWith(GuestPrefix, StringComparison.Ordinal);
        if (code.Length > MaximumLength || (!guest && !code.StartsWith(LegacyPrefix, StringComparison.Ordinal)))
            throw Invalid();
        var payload = code[(guest ? GuestPrefix.Length : LegacyPrefix.Length)..];
        if (!payload.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) throw Invalid();
        try
        {
            using var json = JsonDocument.Parse(Base64Url.DecodeFromChars(payload));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != (guest ? 4 : 3)
                || !root.TryGetProperty("server", out var site)
                || !root.TryGetProperty("agentToken", out var agent)
                || !root.TryGetProperty("publishToken", out var publish)) throw Invalid();
            var origin = site.GetString();
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps
                || server.UserInfo.Length != 0 || !server.IsWellFormedOriginalString()
                || !(string.Equals(origin, server.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(origin, server.GetLeftPart(UriPartial.Authority) + "/", StringComparison.OrdinalIgnoreCase)))
                throw new AgentException("Le code doit contenir l’adresse HTTPS du site, sans chemin ni identifiants.");
            var agentToken = agent.GetString();
            var publishToken = publish.GetString();
            if (!AgentWorker.IsValidToken(agentToken) || !AgentWorker.IsValidToken(publishToken)
                || agentToken == publishToken) throw Invalid();
            return new AccessCode(server, agentToken!, publishToken!, guest ? ReadExpiry(root) : null);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException)
        {
            throw Invalid();
        }
    }

    // Informational only. The server decides expiry, including the stop grace period.
    private static DateTimeOffset ReadExpiry(JsonElement root)
    {
        if (!root.TryGetProperty("expiresAt", out var field)
            || !GuestAccess.TryParseExpiry(field.GetString(), out var expiry)) throw Invalid();
        return expiry;
    }

    private static AgentException Invalid() => new("Code d’accès invalide. Colle le code complet commençant par LOLWATCH2- ou LOLWATCH1-.");
    public override string ToString() => "Accès LoL Watch [masqué]";
}
