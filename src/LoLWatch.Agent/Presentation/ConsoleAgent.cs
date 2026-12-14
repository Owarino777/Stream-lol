using System.Globalization;
using System.Text;
using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Core.Infrastructure;

namespace LoLWatch.Agent.Presentation;

public sealed class ConsoleAgent(HttpClient riotHttp, ILeagueClient league)
{
    private ObservationService? _observations;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        ConsoleStyle.WriteLine("LoL Watch — agent local EUW", ConsoleColor.DarkYellow);
        Console.WriteLine("Ouvre LoL et connecte-toi avant de lancer une observation.");
        while (!cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine("\n1. Rechercher une partie\n2. Rechercher et observer\n3. Arrêter l'observation\n4. Vérifier la connexion au client LoL\n5. Remplacer la clé API Riot\n0. Fermer l'agent (l'observation reste ouverte)");
            Console.Write("Choix : ");
            var choice = Console.ReadLine();
            if (choice is null or "0")
                return;

            try
            {
                switch (choice.Trim())
                {
                    case "1":
                    case "2":
                        var player = ReadPlayer();
                        var observations = GetObservations();
                        Console.WriteLine("Recherche en cours…");
                        var game = choice.Trim() == "1"
                            ? await observations.FindAsync(player, cancellationToken)
                            : await observations.ObserveAsync(player, cancellationToken);
                        PrintGame(game);
                        if (choice.Trim() == "2")
                            Console.WriteLine("Demande de lancement acceptée par la LCU. Attends l'ouverture du jeu ; le mode spectateur peut être différé.");
                        break;
                    case "3":
                        Console.WriteLine(await league.StopAsync(cancellationToken)
                            ? "Demande d'arrêt de l'observation acceptée par la LCU."
                            : "Aucune observation active signalée par le client LoL.");
                        break;
                    case "4":
                        Console.WriteLine($"Client LoL joignable. État : {SafePhase(await league.GetPhaseAsync(cancellationToken))}.");
                        break;
                    case "5":
                        _observations = CreateObservations(ReadSecret());
                        Console.WriteLine("Clé remplacée en mémoire. Elle n'est pas enregistrée sur disque.");
                        break;
                    default:
                        Console.WriteLine("Choisis un numéro entre 0 et 5.");
                        break;
                }
            }
            catch (AgentException error)
            {
                ConsoleStyle.WriteLine($"Erreur : {error.Message}", ConsoleColor.Red);
            }
        }
    }

    private ObservationService GetObservations()
    {
        if (_observations is not null)
            return _observations;
        var key = Environment.GetEnvironmentVariable("RIOT_API_KEY");
        _observations = CreateObservations(string.IsNullOrWhiteSpace(key) ? ReadSecret() : key);
        return _observations;
    }

    private ObservationService CreateObservations(string key) =>
        new(new RiotApiClient(riotHttp, key), league);

    private static RiotId ReadPlayer()
    {
        Console.Write("Riot ID du joueur (Pseudo#TAG) : ");
        return RiotId.Parse(Console.ReadLine() ?? "");
    }

    public static string ReadSecret(string prompt = "Clé API Riot (saisie masquée, Échap pour annuler) : ",
        int maxLength = 256, CancellationToken ct = default)
    {
        if (Console.IsInputRedirected)
            throw new AgentException("La saisie masquée nécessite un terminal interactif.");

        Console.Write(prompt);
        var buffer = new StringBuilder();
        while (true)
        {
            if (ct.CanBeCanceled && !Console.KeyAvailable)
            {
                if (ct.WaitHandle.WaitOne(60)) ct.ThrowIfCancellationRequested();
                continue;
            }
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                if (buffer.Length > maxLength) throw new AgentException("Saisie trop longue.");
                return buffer.ToString().Trim();
            }
            if (key.Key == ConsoleKey.Escape)
            {
                Console.WriteLine();
                throw new AgentException("Saisie de la clé annulée.");
            }
            if (key.Key == ConsoleKey.Backspace && buffer.Length > 0)
                buffer.Length--;
            else if (!char.IsControl(key.KeyChar) && buffer.Length <= maxLength)
                buffer.Append(key.KeyChar);
        }
    }

    private static void PrintGame(ActiveGame game)
    {
        var minutes = (game.LengthSeconds / 60).ToString(CultureInfo.InvariantCulture);
        Console.WriteLine($"Partie {game.GameId} — {game.PlatformId} — durée indiquée : {minutes} min.");
        Console.WriteLine(game.CanSpectate
            ? "Clé de chiffrement Riot disponible (masquée). L'observation nécessite aussi un ami en partie."
            : "Aucune clé de chiffrement Riot utilisable. Le lancement est impossible.");
    }

    public static string SafePhase(string phase) => phase switch
    {
        "None" => "Accueil",
        "Lobby" => "Salon",
        "Matchmaking" => "Recherche de partie",
        "ReadyCheck" => "Confirmation de partie",
        "ChampSelect" => "Sélection des champions",
        "GameStart" => "Démarrage du jeu",
        "InProgress" => "Partie ou observation en cours",
        "Reconnect" => "Reconnexion",
        "WaitingForStats" or "PreEndOfGame" or "EndOfGame" => "Fin de partie",
        _ => "État non reconnu"
    };
}
