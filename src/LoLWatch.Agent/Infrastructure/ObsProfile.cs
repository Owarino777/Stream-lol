using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

internal static class ObsProfile
{
    internal const string Name = "LoL Watch";
    internal const int Width = 1280, Height = 720;

    // SimpleOutput forwards x264Settings to x264 only with UseAdvanced.
    // WHIP also sets bf=0. keyint is in frames (2 seconds at 30 fps).
    private static readonly (string Section, string Key, string Value)[] Settings =
    [
        ("Output", "Mode", "Simple"),
        ("SimpleOutput", "StreamEncoder", "x264"),
        ("SimpleOutput", "StreamAudioEncoder", "opus"),
        ("SimpleOutput", "VBitrate", "4000"),
        ("SimpleOutput", "UseAdvanced", "true"),
        ("SimpleOutput", "x264Settings", "profile=baseline bframes=0 keyint=60")
    ];

    internal static async Task PrepareAsync(IObsRpc rpc, CancellationToken ct)
    {
        var version = (await rpc.RequestAsync("GetVersion", null, ct)).GetProperty("obsVersion").GetString();
        if (!int.TryParse(version?.Split('.')[0], out var major) || major < 30)
            throw new AgentException(ObsStartup.Install);
        await EnsureIdleAsync(rpc, ct);
        var list = await rpc.RequestAsync("GetProfileList", null, ct);
        var current = list.GetProperty("currentProfileName").GetString();
        var profiles = list.GetProperty("profiles").EnumerateArray().Select(p => p.GetString()).ToArray();
        if (current != Name)
            await SelectAsync(rpc, Name, !profiles.Contains(Name), ct);

        var reload = false;
        foreach (var (parameterCategory, parameterName, parameterValue) in Settings)
        {
            var actual = await rpc.RequestAsync("GetProfileParameter", new { parameterCategory, parameterName }, ct);
            if (actual.GetProperty("parameterValue").GetString() == parameterValue) continue;
            await rpc.RequestAsync("SetProfileParameter", new { parameterCategory, parameterName, parameterValue }, ct);
            reload |= parameterName is "Mode" or "StreamEncoder" or "StreamAudioEncoder";
        }
        // SetProfileParameter saves the profile. OBS instantiates its encoders on profile activation.
        if (reload)
        {
            var other = current != Name ? current : profiles.FirstOrDefault(name => name != Name);
            var temporary = other is null;
            other ??= $"LoL Watch {Guid.NewGuid():N}";
            await SelectAsync(rpc, other, temporary, ct);
            await SelectAsync(rpc, Name, false, ct);
            if (temporary) await rpc.RequestAsync("RemoveProfile", new { profileName = other }, ct);
        }
        await rpc.RequestAsync("SetVideoSettings", new
        {
            baseWidth = Width,
            baseHeight = Height,
            outputWidth = Width,
            outputHeight = Height,
            fpsNumerator = 30,
            fpsDenominator = 1
        }, ct);
    }

    internal static async Task EnsureIdleAsync(IObsRpc rpc, CancellationToken ct)
    {
        var outputs = await rpc.RequestAsync("GetOutputList", null, ct);
        if (outputs.GetProperty("outputs").EnumerateArray().Any(o => o.GetProperty("outputActive").GetBoolean()))
            throw new AgentException("OBS utilise déjà une sortie. Arrête la diffusion, l’enregistrement, le tampon de relecture ou la caméra virtuelle.");
    }

    private static async Task SelectAsync(IObsRpc rpc, string profileName, bool create, CancellationToken ct)
    {
        await rpc.RequestAsync(create ? "CreateProfile" : "SetCurrentProfile", new { profileName }, ct);
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var list = await rpc.RequestAsync("GetProfileList", null, ct);
            if (list.GetProperty("currentProfileName").GetString() == profileName) return;
            await Task.Delay(100, ct);
        }
        throw new AgentException("OBS n’a pas confirmé le changement de profil. Vérifie ses fenêtres de dialogue.");
    }
}
