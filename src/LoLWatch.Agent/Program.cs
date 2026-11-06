using System.Text;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Domain;

Console.OutputEncoding = Encoding.UTF8;
try
{
    var lockfile = LockfileReader.DefaultPath;
    var diagnostic = false;
    string? obsAction = null;
    Uri? whip = null;
    Uri? serverAddress = null;
    for (var index = 0; index < args.Length; index++)
    {
        switch (args[index])
        {
            case "--help":
            case "-h":
                Console.WriteLine("LoL Watch — agent local EUW\n\nSans option : menu interactif.\n--diagnostic : tester uniquement la connexion LCU, sans clé API Riot.\n--lockfile CHEMIN : utiliser un autre fichier d'accès LCU.\n--obs-diagnostic : vérifier la connexion à OBS.\n--obs-start URL_WHIP : diffuser la scène LoL Watch vers cette adresse.\n--obs-stop : arrêter le streaming OBS.\n--server URL : recevoir les missions du serveur web.\n--help : afficher cette aide.");
                return 0;
            case "--diagnostic":
                diagnostic = true;
                break;
            case "--lockfile" when index + 1 < args.Length:
                lockfile = args[++index];
                break;
            case "--obs-diagnostic":
            case "--obs-stop":
                obsAction = args[index];
                break;
            case "--obs-start" when index + 1 < args.Length:
                obsAction = args[index];
                if (!Uri.TryCreate(args[++index], UriKind.Absolute, out whip))
                    throw new AgentException("Adresse WHIP invalide.");
                ObsController.ValidateWhip(whip);
                break;
            case "--server" when index + 1 < args.Length:
                if (!Uri.TryCreate(args[++index], UriKind.Absolute, out serverAddress))
                    throw new AgentException("Adresse serveur invalide.");
                break;
            default:
                throw new AgentException("Option inconnue ou valeur manquante. Utilise --help.");
        }
    }

    if (obsAction is not null)
    {
        var password = Environment.GetEnvironmentVariable("OBS_PASSWORD")
            ?? ConsoleAgent.ReadSecret("Mot de passe WebSocket OBS (saisie masquée) : ");
        var obs = new ObsController(password);
        if (obsAction == "--obs-diagnostic")
            Console.WriteLine($"OBS joignable — version {await obs.DiagnoseAsync(CancellationToken.None)}.");
        else if (obsAction == "--obs-start")
        {
            await obs.StartAsync(whip!, CancellationToken.None);
            Console.WriteLine("Demande de streaming acceptée par OBS.");
        }
        else
        {
            await obs.StopAsync(CancellationToken.None);
            Console.WriteLine("Streaming OBS arrêté ou déjà inactif.");
        }
        return 0;
    }

    using var riotHttp = AgentHttpClients.CreateRiot();
    using var lcuHttp = AgentHttpClients.CreateLcu();
    var lockfileReader = new LockfileReader(lockfile);
    var league = new LcuClient(lcuHttp, lockfileReader.Read, new WindowsWatchProcessController(lockfile));
    if (serverAddress is not null)
    {
        var lockDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoLWatch");
        Directory.CreateDirectory(lockDirectory);
        FileStream workerLock;
        try { workerLock = new FileStream(Path.Combine(lockDirectory, "agent.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new AgentException("Un agent de missions est déjà ouvert sur ce PC."); }
        using var ownedWorkerLock = workerLock;
        var token = Environment.GetEnvironmentVariable("AGENT_TOKEN")
            ?? ConsoleAgent.ReadSecret("Clé de connexion de l'agent (saisie masquée) : ");
        var password = Environment.GetEnvironmentVariable("OBS_PASSWORD")
            ?? ConsoleAgent.ReadSecret("Mot de passe WebSocket OBS (saisie masquée) : ");
        var publishToken = Environment.GetEnvironmentVariable("MEDIAMTX_PUBLISH_TOKEN")
            ?? ConsoleAgent.ReadSecret("Clé de publication MediaMTX (saisie masquée) : ");
        using var server = AgentWorker.CreateServerClient(serverAddress, token);
        using var shutdown = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
        try { await new AgentWorker(server, league, new ObsController(password, publishToken)).RunAsync(shutdown.Token); }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        return 0;
    }
    if (diagnostic)
    {
        var phase = await league.GetPhaseAsync(CancellationToken.None);
        Console.WriteLine($"LCU joignable. État : {ConsoleAgent.SafePhase(phase)}.");
        return 0;
    }

    await new ConsoleAgent(riotHttp, league).RunAsync(CancellationToken.None);
    return 0;
}
catch (AgentException error)
{
    Console.Error.WriteLine($"Erreur : {error.Message}");
    return 1;
}
catch (Exception)
{
    // Do not expose a stack trace or remote exception that may contain credentials.
    Console.Error.WriteLine("Erreur technique inattendue. Relance l'agent ; si le problème persiste, indique l'action effectuée sans joindre de clé ni le lockfile.");
    return 1;
}
