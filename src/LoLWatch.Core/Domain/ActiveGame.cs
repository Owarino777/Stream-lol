using System.Globalization;

namespace LoLWatch.Core.Domain;

public sealed class ActiveGame
{
    private readonly string? _spectatorKey;
    public long GameId { get; }
    public string PlatformId { get; }
    public long LengthSeconds { get; }
    public bool CanSpectate => IsValidKey(_spectatorKey);

    private static bool IsValidKey(string? key) => !string.IsNullOrEmpty(key)
        && key.Length <= 512
        && key.All(c => char.IsAsciiLetterOrDigit(c) || "+/=_-".Contains(c));

    public ActiveGame(long gameId, string platformId, string? spectatorKey, long lengthSeconds)
    {
        if (gameId <= 0)
            throw new AgentException("Riot a renvoyé un identifiant de partie invalide.");
        if (platformId != "EUW1")
            throw new AgentException("Cette version de l'agent prend en charge uniquement les parties EUW.");

        GameId = gameId;
        PlatformId = platformId;
        LengthSeconds = Math.Max(0, lengthSeconds);
        _spectatorKey = spectatorKey;
    }

    internal void EnsureEncryptionKey()
    {
        if (!CanSpectate)
            throw new AgentException("Riot ne fournit pas de clé spectateur utilisable pour cette partie. L'observation est impossible avec cette réponse.");
    }

    public string[] BuildLaunchArguments()
    {
        EnsureEncryptionKey();
        return
        [
            $"spectator spectator.euw1.lol.pvp.net:8080 {_spectatorKey} {GameId.ToString(CultureInfo.InvariantCulture)} {PlatformId}",
            "-UseRads",
            "-GameBaseDir=.."
        ];
    }

    public string[] BuildLaunchArguments(string friendSpectatorKey, string? targetPuuid)
    {
        if (!IsValidKey(friendSpectatorKey))
            throw new AgentException("La clé spectateur fournie par la présence de cet ami est invalide.");
        if (targetPuuid?.Length != 36 || !Guid.TryParseExact(targetPuuid, "D", out _))
            throw new AgentException("Le client LoL n'a pas fourni de PUUID valide pour cet ami.");

        return [.. BuildLaunchArguments(), $"-SpectatorKey={friendSpectatorKey}", $"-TargetPuuid={targetPuuid}"];
    }

    public override string ToString() => $"Partie {GameId} ({PlatformId})";

    public string GetSpectatorKeyForAgent()
    {
        EnsureEncryptionKey();
        return _spectatorKey!;
    }
}
