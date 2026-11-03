using System.Globalization;

namespace LoLWatch.Core.Domain;

public sealed class ActiveGame
{
    private readonly string? _spectatorKey;
    public long GameId { get; }
    public string PlatformId { get; }
    public long LengthSeconds { get; }
    public bool CanSpectate => !string.IsNullOrEmpty(_spectatorKey)
        && _spectatorKey.Length <= 512
        && _spectatorKey.All(c => char.IsAsciiLetterOrDigit(c) || "+/=_-".Contains(c));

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

    public string[] BuildLaunchArguments()
    {
        if (!CanSpectate)
            throw new AgentException("Riot ne fournit pas de clé spectateur utilisable pour cette partie. L'observation est impossible avec cette réponse.");

        return
        [
            $"spectator spectator.euw1.lol.pvp.net:8080 {_spectatorKey} {GameId.ToString(CultureInfo.InvariantCulture)} {PlatformId}",
            "-UseRads",
            "-GameBaseDir=.."
        ];
    }

    public override string ToString() => $"Partie {GameId} ({PlatformId})";

    public string GetSpectatorKeyForAgent()
    {
        _ = BuildLaunchArguments();
        return _spectatorKey!;
    }
}
