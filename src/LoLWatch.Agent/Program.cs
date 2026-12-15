using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

var ui = ConsoleUi.Current;
try
{
    var lockfile = LockfileReader.DefaultPath;
    var diagnostic = false;
    var professor = false;
    var replaceCode = false;
    var watch = false;
    string? obsAction = null;
    Uri? whip = null;
    Uri? serverAddress = null;
    for (var index = 0; index < args.Length; index++)
    {
        switch (args[index])
        {
            case "--help":
            case "-h":
                ui.WriteLine("""
                    LoL Watch — agent local EUW

                    --invite [--nouveau-code] Observer un ami avec le code invité.
                    --server URL [--watch]    Recevoir les missions du site, avec invite si --watch.
                    --lockfile CHEMIN         Utiliser un autre fichier d’accès LCU.
                    --diagnostic              Tester la connexion LCU sans clé API Riot.
                    --obs-diagnostic          Vérifier la connexion à OBS.
                    --obs-start URL_WHIP      Diffuser la scène LoL Watch vers cette adresse.
                    --obs-stop                Arrêter le streaming OBS.
                    --help                    Afficher cette aide.
                    Sans option               Menu interactif.
                    """);
                return 0;
            case "--diagnostic":
                diagnostic = true;
                break;
            case "--invite":
            case "--prof": // Compatibilité avec les anciens lanceurs.
                professor = true;
                break;
            case "--nouveau-code":
                replaceCode = true;
                break;
            case "--watch":
                watch = true;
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

    if (replaceCode && !professor || professor && (serverAddress is not null || diagnostic || obsAction is not null)
        || watch && (serverAddress is null || diagnostic || obsAction is not null))
        throw new AgentException("Utilise --invite [--nouveau-code] ou --server URL --watch. Tu peux ajouter --lockfile CHEMIN.");

    if (obsAction is not null)
    {
        var config = ObsConfiguration.Load(Environment.GetEnvironmentVariable("OBS_PASSWORD"));
        var obs = new ObsController(config.Password, port: config.Port);
        if (obsAction == "--obs-diagnostic")
            ui.Success($"OBS joignable — version {await obs.DiagnoseAsync(CancellationToken.None)}.");
        else if (obsAction == "--obs-start")
        {
            await obs.StartAsync(whip!, CancellationToken.None);
            ui.Success("Demande de streaming acceptée par OBS.");
        }
        else
        {
            await obs.StopAsync(CancellationToken.None);
            ui.Success("Streaming OBS arrêté ou déjà inactif.");
        }
        return 0;
    }

    using var lcuHttp = AgentHttpClients.CreateLcu();
    var lockfileReader = new LockfileReader(lockfile);
    IWatchProcessController processes = OperatingSystem.IsWindows()
        ? new WindowsWatchProcessController(lockfile) : new UnixWatchProcessController(lockfile);
    var league = new LcuClient(lcuHttp, lockfileReader.Read, processes);
    if (serverAddress is not null || professor)
    {
        if (professor) ProfessorSetup.CheckWorkstation(lockfileReader);
        else if (watch && ui.Interactive) ProfessorSetup.Welcome();
        var lockDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoLWatch");
        Directory.CreateDirectory(lockDirectory);
        FileStream workerLock;
        try { workerLock = new FileStream(Path.Combine(lockDirectory, "agent.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new AgentException("Un agent de missions est déjà ouvert sur ce poste."); }
        using var ownedWorkerLock = workerLock;
        using var shutdown = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e) { e.Cancel = true; shutdown.Cancel(); }
        Console.CancelKeyPress += Cancel;
        try
        {
            var ct = shutdown.Token;
            var agentId = Guid.NewGuid();
            var code = professor ? await ProfessorSetup.GetAccessAsync(replaceCode, agentId, ct) : null;
            var token = code?.AgentToken ?? Environment.GetEnvironmentVariable("AGENT_TOKEN")
                ?? ConsoleAgent.ReadSecret("Clé de connexion de l'agent (saisie masquée) : ", ct: ct);
            var publishToken = code?.PublishToken ?? Environment.GetEnvironmentVariable("MEDIAMTX_PUBLISH_TOKEN")
                ?? ConsoleAgent.ReadSecret("Clé de publication MediaMTX (saisie masquée) : ", ct: ct);
            // The agent uses these in memory. Neither OBS nor the browser should inherit them.
            foreach (var name in new[] { "AGENT_TOKEN", "GUEST_AGENT_TOKEN", "MEDIAMTX_PUBLISH_TOKEN", "ADMIN_TOKEN", "RIOT_API_KEY" })
                Environment.SetEnvironmentVariable(name, null);
            using var server = AgentWorker.CreateServerClient(code?.Server ?? serverAddress!, token, agentId);
            ui.WriteLine(ui.Indent(AgentPresence.Label(agentId, code?.ExpiresAt is not null)));
            var obs = await ObsController.PrepareAsync(publishToken, ct, professor || watch);
            using var cameraHttp = await ProfessorSetup.PrepareCameraAsync(lockfileReader, league, ct);
            var worker = new AgentWorker(server, league, obs,
                cameraHttp is null ? null : () => new GameCameraClient(cameraHttp));
            if (watch || professor)
                await ProfessorSetup.RunWatchAsync(server, worker, agentId, publishToken, professor, ct);
            else await worker.RunAsync(ct);
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        finally { Console.CancelKeyPress -= Cancel; }
        return 0;
    }
    if (diagnostic)
    {
        var phase = await league.GetPhaseAsync(CancellationToken.None);
        ui.Success($"LCU joignable. État : {ConsoleAgent.SafePhase(phase)}.");
        return 0;
    }

    using var riotHttp = AgentHttpClients.CreatePublic();
    await new ConsoleAgent(riotHttp, league).RunAsync(CancellationToken.None);
    return 0;
}
catch (Exception error) when (error is AgentException or GuestExpiredException)
{
    ui.Error($"Erreur : {error.Message}", standardError: true);
    return 1;
}
catch (Exception)
{
    // Do not expose a stack trace or remote exception that may contain credentials.
    ui.Error("Erreur technique inattendue. Relance l'agent ; si le problème persiste, indique l'action effectuée sans joindre de clé ni le lockfile.",
        standardError: true);
    return 1;
}
