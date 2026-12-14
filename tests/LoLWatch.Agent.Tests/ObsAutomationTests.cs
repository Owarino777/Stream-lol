using System.Runtime.InteropServices;
using System.Text.Json;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Tests;

public sealed class ObsAutomationTests
{
    [Theory]
    [InlineData("WINDOWS", "appdata")]
    [InlineData("OSX", "home/Library/Application Support")]
    [InlineData("LINUX", "home/.config")]
    public void ConfigurationPathUsesEachPlatform(string platform, string root)
    {
        var path = ObsConfiguration.PathFor(OSPlatform.Create(platform), "home", "appdata");
        Assert.Equal(root + "/obs-studio/plugin_config/obs-websocket/config.json", path.Replace('\\', '/'));
    }

    [Fact]
    public void EnabledConfigurationReadsCustomPortAndPassword()
    {
        var config = ReadFixture("""{"server_enabled":true,"server_port":4567,"server_password":"local-only"}""");
        Assert.Equal(4567, config.Port);
        Assert.Equal("local-only", config.Password);
        Assert.DoesNotContain("local-only", config.ToString());
    }

    [Theory]
    [InlineData(null, "absente")]
    [InlineData("""{"server_enabled":false,"server_password":"local-only"}""", "Active le serveur")]
    [InlineData("""{"server_enabled":true,"server_password":""}""", "mot de passe")]
    [InlineData("""{"server_enabled":true,"auth_required":false,"server_password":"local-only"}""", "authentification")]
    [InlineData("""{"server_enabled":true,"server_port":65536,"server_password":"local-only"}""", "Port")]
    [InlineData("""{"server_enabled":true,"server_password":"local-only" """, "illisible")]
    public void MissingDisabledOrInvalidConfigurationGivesSafeInstructions(string? json, string expected)
    {
        var error = Assert.Throws<AgentException>(() => ReadFixture(json));
        Assert.Contains(expected, error.Message);
        Assert.Contains("OBS › Outils › Paramètres du serveur WebSocket", error.Message);
        Assert.DoesNotContain("local-only", error.Message);
    }

    private static ObsConfiguration ReadFixture(string? json)
    {
        var directory = Directory.CreateTempSubdirectory("lolwatch-obs-");
        var file = Path.Combine(directory.FullName, "config.json");
        try
        {
            if (json is not null) File.WriteAllText(file, json);
            return ObsConfiguration.Read(file);
        }
        finally
        {
            File.Delete(file);
            directory.Delete();
        }
    }

    [Fact]
    public async Task ProfileCreationSelectsH264BaselineWithoutBFramesAndOpus()
    {
        var rpc = new FakeRpc();
        await ObsProfile.PrepareAsync(rpc, default);
        Assert.Equal("LoL Watch", rpc.Single("CreateProfile").GetProperty("profileName").GetString());
        var profile = rpc.Sent("SetProfileParameter").ToDictionary(
            p => p.GetProperty("parameterName").GetString()!, p => p.GetProperty("parameterValue").GetString());
        Assert.Equal("Simple", profile["Mode"]);
        Assert.Equal("x264", profile["StreamEncoder"]);
        Assert.Equal("opus", profile["StreamAudioEncoder"]);
        Assert.Equal("true", profile["UseAdvanced"]);
        Assert.Equal("profile=baseline bframes=0 keyint=60", profile["x264Settings"]);
        Assert.Equal("4000", profile["VBitrate"]);
        var video = rpc.Single("SetVideoSettings");
        Assert.Equal(1280, video.GetProperty("outputWidth").GetInt32());
        Assert.Equal(720, video.GetProperty("outputHeight").GetInt32());
        Assert.Equal(30, video.GetProperty("fpsNumerator").GetInt32());
        Assert.Equal(1, video.GetProperty("fpsDenominator").GetInt32());
        Assert.Equal(["Personal", "LoL Watch"], rpc.Sent("SetCurrentProfile").Select(p => p.GetProperty("profileName").GetString()));
    }

    [Fact]
    public async Task ActiveOutputPreventsAnyChange()
    {
        var rpc = new FakeRpc { Active = true };
        await Assert.ThrowsAsync<AgentException>(() => ObsProfile.PrepareAsync(rpc, default));
        Assert.Empty(rpc.Sent("CreateProfile"));
        Assert.Empty(rpc.Sent("SetProfileParameter"));
    }

    [Fact]
    public async Task MacCaptureTargetsOnlyTheCurrentGameWindowAndFitsCanvas()
    {
        var rpc = new FakeRpc();
        await new ObsCapture(rpc, "LoL Watch", OSPlatform.OSX).ActivateAsync(default);
        Assert.Equal("LoL Watch", rpc.Single("CreateSceneCollection").GetProperty("sceneCollectionName").GetString());
        Assert.Equal("LoL Watch", rpc.Single("CreateScene").GetProperty("sceneName").GetString());
        Assert.True(rpc.Single("SetInputMute").GetProperty("inputMuted").GetBoolean());
        var input = rpc.Single("CreateInput");
        Assert.Equal("screen_capture", input.GetProperty("inputKind").GetString());
        Assert.False(input.GetProperty("sceneItemEnabled").GetBoolean());
        Assert.Equal(1, input.GetProperty("inputSettings").GetProperty("type").GetInt32());
        var settings = rpc.Single("SetInputSettings").GetProperty("inputSettings");
        Assert.Equal(1, settings.GetProperty("type").GetInt32());
        Assert.Equal(321, settings.GetProperty("window").GetInt32());
        var transform = rpc.Single("SetSceneItemTransform").GetProperty("sceneItemTransform");
        Assert.Equal("OBS_BOUNDS_SCALE_INNER", transform.GetProperty("boundsType").GetString());
        Assert.Equal(1280, transform.GetProperty("boundsWidth").GetInt32());
        Assert.Equal(720, transform.GetProperty("boundsHeight").GetInt32());
    }

    [Fact]
    public async Task ManualMacCaptureRejectsDisplayButAllowsVerifiedWindow()
    {
        var items = JsonSerializer.SerializeToElement(new[] { new { sourceName = "Test", sceneItemEnabled = true, inputKind = "screen_capture" } });
        await Assert.ThrowsAsync<AgentException>(() => ObsController.EnsureManualCaptureAsync(new FakeRpc { MacType = 0 }, items, default));
        await ObsController.EnsureManualCaptureAsync(new FakeRpc(), items, default);
    }

    [Fact]
    public void MacCaptureAcceptsOnlyTheGameAndANumericWindowId()
    {
        var windows = JsonSerializer.SerializeToElement(new[]
        {
            new { itemName = "[LeagueClientUx] League of Legends", itemEnabled = true, itemValue = 120 },
            new { itemName = "[LeagueofLegends] League of Legends", itemEnabled = true, itemValue = 0 },
            new { itemName = "[LeagueOfLegends] League of Legends (TM) Client", itemEnabled = true, itemValue = 454 }
        });
        Assert.Equal(454, ObsCapture.FindWindow("screen_capture", windows)?.GetInt32());
    }

    [Fact]
    public void WindowsCaptureUsesTheValueProvidedByObsAndRejectsAmbiguousWindows()
    {
        var game = new { itemName = "[League of Legends.exe]: League of Legends (TM) Client", itemEnabled = true, itemValue = "obs-encoded-window" };
        var client = new { itemName = "[LeagueClientUx.exe]: League of Legends", itemEnabled = true, itemValue = "launcher" };
        Assert.Null(ObsCapture.FindWindow("game_capture", JsonSerializer.SerializeToElement(new[] { client })));
        var selected = ObsCapture.FindWindow("game_capture", JsonSerializer.SerializeToElement(new[] { client, game }));
        Assert.Equal(game.itemValue, selected?.GetString());
        Assert.Throws<AgentException>(() => ObsCapture.FindWindow("game_capture", JsonSerializer.SerializeToElement(new[] { game, game })));
    }

    [Theory]
    [InlineData("monitor_capture")]
    [InlineData("screen_capture")]
    [InlineData("window_capture")]
    [InlineData("pipewire-desktop-capture-source")]
    [InlineData(null)]
    public void AutomaticSceneRejectsUnrelatedVisibleInputs(string? kind)
    {
        var items = JsonSerializer.SerializeToElement(new[] { new { sourceName = "Other", sceneItemEnabled = true, inputKind = kind } });
        Assert.Throws<AgentException>(() => ObsCapture.ValidateItems(items, "screen_capture"));
    }

    private sealed class FakeRpc : IObsRpc
    {
        private readonly List<(string Request, JsonElement Data)> _calls = [];
        private string _profile = "Personal";
        private string _collection = "Personal";
        private bool _visible;
        public bool Active { get; init; }
        public int MacType { get; init; } = 1;

        public IEnumerable<JsonElement> Sent(string request) => _calls.Where(c => c.Request == request).Select(c => c.Data);
        public JsonElement Single(string request) => Assert.Single(Sent(request));

        public Task<JsonElement> RequestAsync(string type, object? data, CancellationToken cancellationToken)
        {
            var args = JsonSerializer.SerializeToElement(data);
            _calls.Add((type, args));
            if (type is "CreateProfile" or "SetCurrentProfile") _profile = args.GetProperty("profileName").GetString()!;
            if (type == "CreateSceneCollection") _collection = args.GetProperty("sceneCollectionName").GetString()!;
            if (type == "SetSceneItemEnabled") _visible = args.GetProperty("sceneItemEnabled").GetBoolean();
            object response = type switch
            {
                "GetVersion" => new { obsVersion = "30.0.0" },
                "GetOutputList" => new { outputs = new[] { new { outputActive = Active } } },
                "GetProfileList" => new { currentProfileName = _profile, profiles = new[] { _profile } },
                "GetProfileParameter" => new { parameterValue = (string?)null },
                "GetSceneCollectionList" => new { currentSceneCollectionName = _collection, sceneCollections = new[] { _collection } },
                "GetSceneList" => new { currentProgramSceneName = "LoL Watch", scenes = Array.Empty<object>() },
                "GetSpecialInputs" => new { mic1 = "Microphone", desktop1 = (string?)null },
                "GetInputKindList" => new { inputKinds = new[] { "screen_capture" } },
                "GetInputSettings" => new { inputSettings = new { type = MacType, window = 321 } },
                "GetSceneItemList" => new
                {
                    sceneItems = _visible ? [new { sourceName = "LoL Watch — jeu", inputKind = "screen_capture", sceneItemEnabled = true }]
                        : Array.Empty<object>()
                },
                "CreateInput" => new { sceneItemId = 12 },
                "GetInputPropertiesListPropertyItems" => new
                {
                    propertyItems = new[] { new { itemName = "[League of Legends] League of Legends", itemEnabled = true, itemValue = 321 } }
                },
                "GetSceneItemTransform" => new { sceneItemTransform = new { sourceWidth = 1440, sourceHeight = 900 } },
                _ => new { }
            };
            return Task.FromResult(JsonSerializer.SerializeToElement(response));
        }
    }
}
