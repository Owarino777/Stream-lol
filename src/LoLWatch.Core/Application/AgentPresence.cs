using System.Text.Json.Serialization;

namespace LoLWatch.Core.Application;

// Workstation identity, guest status and expiry are determined by the server.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AgentPresence(
    [property: JsonRequired] string? Phase,
    [property: JsonRequired] bool ObsReady,
    [property: JsonRequired] bool CameraAvailable)
{
    private static readonly Dictionary<string, string> Phases = new(StringComparer.Ordinal)
    {
        ["None"] = "Accueil",
        ["Lobby"] = "Salon",
        ["Matchmaking"] = "Recherche de partie",
        ["ReadyCheck"] = "Confirmation de partie",
        ["ChampSelect"] = "Sélection des champions",
        ["GameStart"] = "Démarrage du jeu",
        ["WatchStarted"] = "Démarrage de l’observation",
        ["InProgress"] = "Partie ou observation en cours",
        ["Reconnect"] = "Reconnexion",
        ["WaitingForStats"] = "Fin de partie",
        ["PreEndOfGame"] = "Fin de partie",
        ["EndOfGame"] = "Fin de partie"
    };

    public static string? KnownPhase(string? phase) =>
        phase is not null && Phases.ContainsKey(phase) ? phase : null;

    public static string DescribePhase(string? phase) =>
        phase is null ? "Indisponible" : Phases.GetValueOrDefault(phase, "État non reconnu");

    public static string Label(Guid id, bool guest) =>
        $"Poste {id.ToString("N")[..4]}" + (guest ? " (invité)" : "");
}
