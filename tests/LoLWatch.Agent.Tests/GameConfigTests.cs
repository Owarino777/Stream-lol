using System.Text;
using System.Text.Json.Nodes;
using LoLWatch.Agent.Infrastructure;

namespace LoLWatch.Agent.Tests;

public sealed class GameConfigTests : IDisposable
{
    private const string Suffix = ".lolwatch-sauvegarde";
    private const string Disabled = "[General]\nEnableReplayApi=0\n";
    private const string Enabled = "[General]\nEnableReplayApi=1\n";
    private readonly string _directory = Directory.CreateTempSubdirectory("lolwatch-config-").FullName;
    private string Cfg => Path.Combine(_directory, "game.cfg");
    private string Json => Path.Combine(_directory, "PersistedSettings.json");

    public GameConfigTests()
    {
        File.WriteAllText(Cfg, Disabled);
        File.WriteAllText(Json, "{}");
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void ConfigUsesTheSelectedLockfileDirectoryOnlyOnSupportedPlatforms()
    {
        var reader = new LockfileReader(Path.Combine(_directory, "custom lockfile"));
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
            Assert.Equal(Path.Combine(_directory, "Config"), reader.ConfigDirectory);
        else Assert.Null(reader.ConfigDirectory);
    }

    [Theory]
    [InlineData("[General]\r\nLangue=fr\r\n[Video]\r\nEnableReplayApi=0\r\n",
        "[General]\r\nEnableReplayApi=1\r\nLangue=fr\r\n[Video]\r\nEnableReplayApi=0\r\n")]
    [InlineData("[General]\n  EnableReplayApi = 0  ; réglage\nY=7",
        "[General]\n  EnableReplayApi = 1  ; réglage\nY=7")]
    [InlineData("[Video]\nEnableReplayApi=1\n", "[Video]\nEnableReplayApi=1\n[General]\nEnableReplayApi=1\n")]
    [InlineData("[Video]\r\nY=7", "[Video]\r\nY=7\r\n[General]\r\nEnableReplayApi=1")]
    [InlineData("[General]", "[General]\nEnableReplayApi=1")]
    public void OnlyTheRequiredBytesChange(string input, string expected)
    {
        foreach (var encoding in new[] { new UTF8Encoding(false), Encoding.UTF8, Encoding.Latin1, Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            File.WriteAllText(Cfg, input, encoding);
            Assert.Equal(GameConfigResult.Enabled, GameConfig.Enable(_directory));
            Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes(expected)), File.ReadAllBytes(Cfg));
        }
    }

    [Fact]
    public void DoesNotWriteAFileTooLargeToReadOnTheNextLaunch()
    {
        var original = new string(';', 1024 * 1024);
        File.WriteAllText(Cfg, original);
        Assert.Equal(GameConfigResult.Unavailable, GameConfig.Enable(_directory));
        Assert.Equal(original, File.ReadAllText(Cfg));
        Assert.False(File.Exists(Cfg + Suffix));
    }

    [Fact]
    public void AlreadyEnabledLeavesBothFilesAndTheirTimestampsAlone()
    {
        File.WriteAllText(Cfg, Enabled);
        File.WriteAllText(Json, Settings("""{"name":"EnableReplayApi","value":"1"}"""));
        var timestamp = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Cfg, timestamp);
        File.SetLastWriteTimeUtc(Json, timestamp);
        Assert.Equal(GameConfigResult.Unchanged, GameConfig.Enable(_directory));
        Assert.Equal(timestamp, File.GetLastWriteTimeUtc(Cfg));
        Assert.Equal(timestamp, File.GetLastWriteTimeUtc(Json));
        Assert.Equal(2, Directory.GetFiles(_directory).Length);
    }

    [Fact]
    public void KeepsTheOriginalBackupsAcrossLaterGameUpdates()
    {
        File.WriteAllText(Cfg, Disabled, Encoding.Unicode);
        File.WriteAllText(Json, Settings(""), Encoding.UTF8);
        var originalCfg = File.ReadAllBytes(Cfg);
        var originalJson = File.ReadAllBytes(Json);
        Assert.Equal(GameConfigResult.Enabled, GameConfig.Enable(_directory));
        File.WriteAllText(Cfg, Disabled + "Y=1\n");
        File.WriteAllText(Json, Settings("""{"name":"Other","value":2}"""));
        Assert.Equal(GameConfigResult.Enabled, GameConfig.Enable(_directory));
        Assert.Equal(Enabled + "Y=1\n", File.ReadAllText(Cfg));
        Assert.Equal(originalCfg, File.ReadAllBytes(Cfg + Suffix));
        Assert.Equal(originalJson, File.ReadAllBytes(Json + Suffix));
        Assert.Equal(4, Directory.GetFiles(_directory).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingLockedReadOnlyOrOversizedFileDoesNotPreventObservation(bool persisted)
    {
        var path = persisted ? Json : Cfg;
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(GameConfigResult.Unavailable, GameConfig.Enable(_directory));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try { Assert.Equal(GameConfigResult.Unavailable, GameConfig.Enable(_directory)); }
        finally { File.SetAttributes(path, FileAttributes.Normal); }
        using (var file = File.OpenWrite(path)) file.SetLength(1024 * 1024 + 1);
        Assert.Equal(GameConfigResult.Unavailable, GameConfig.Enable(_directory));
        File.Delete(path);
        if (persisted)
        {
            // Without synchronised settings, game.cfg is still enabled.
            Assert.Equal(GameConfigResult.Enabled, GameConfig.Enable(_directory));
            Assert.Contains("EnableReplayApi=1", File.ReadAllText(Cfg));
            Assert.True(File.Exists(Cfg + ".lolwatch-sauvegarde"));
            Assert.False(File.Exists(Json));
            return;
        }
        Assert.Equal(GameConfigResult.Unavailable, GameConfig.Enable(_directory));
        Assert.Single(Directory.GetFiles(_directory));
    }

    private static string Settings(string entries) =>
        """{"description":"é","files":[{"name":"Other"},{"name":"Game.cfg","sections":[{"name":"General","settings":["""
        + entries + """]},{"name":"Video","settings":[]}]}]}""";

    [Theory]
    [InlineData("""{"name":"Audio","value":23}""",
        """{"name":"Audio","value":23},{"name":"EnableReplayApi","value":"1"}""")]
    [InlineData("""{"name":"EnableReplayApi","value":"0","keep":true},{"name":"Audio","value":23}""",
        """{"name":"EnableReplayApi","value":"1","keep":true},{"name":"Audio","value":23}""")]
    public void UpdatesOrAppendsOnlyThePersistedSetting(string before, string after)
    {
        File.WriteAllText(Cfg, Enabled);
        File.WriteAllText(Json, Settings(before));
        Assert.Equal(GameConfigResult.PersistedOnly, GameConfig.Enable(_directory));
        Assert.False(File.Exists(Cfg + Suffix));
        Assert.Equal(Settings(before), File.ReadAllText(Json + Suffix));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Settings(after)), JsonNode.Parse(File.ReadAllText(Json))));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"files":{"name":"Game.cfg"}}""")]
    [InlineData("""{"files":[{"name":"Game.cfg","sections":[{"name":"General","settings":[null]}]}]}""")]
    [InlineData("""{"files":[{"name":"Game.cfg","sections":[{"name":"Video","settings":[]}]}]}""")]
    public void IgnoresMalformedOrUnknownSettingsWhileEnablingGameCfg(string text)
    {
        File.WriteAllText(Json, text);
        Assert.Equal(GameConfigResult.Enabled, GameConfig.Enable(_directory));
        Assert.Equal(Enabled, File.ReadAllText(Cfg));
        Assert.Equal(text, File.ReadAllText(Json));
        Assert.False(File.Exists(Json + Suffix));
    }
}
