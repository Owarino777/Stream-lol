using System.Text.RegularExpressions;
using LoLWatch.Agent.Presentation;

namespace LoLWatch.Agent.Tests;

public sealed class ConsoleUiTests
{
    private const string Title = "LoL Watch — observation d’un ami EUW";
    private const string StopHint = "Appuie sur S pour arrêter l'observation.";
    private const string Background = "\x1b[48;5;234m";
    private const string Reset = "\x1b[0m";

    private static ConsoleUi Terminal(StringWriter output, bool unicode = true) =>
        new(output, new ConsoleUi.Capabilities(true, true, true, unicode, 80));

    private static string VisibleText(string line) => Regex.Replace(line, @"\x1b\[[0-9;]*[A-Za-z]|\r", "");

    [Theory]
    [InlineData(true, 12, 40)]
    [InlineData(false, 48, 48)]
    [InlineData(true, 120, 60)]
    [InlineData(false, 0, 60)]
    public void BannerUsesTheAvailableAlphabetAndClampsTheWidth(bool unicode, int columns, int width)
    {
        using var output = new StringWriter();
        var ui = new ConsoleUi(output, new ConsoleUi.Capabilities(true, false, false, unicode, columns));
        ui.Banner();
        var text = output.ToString();
        var rule = new string(unicode ? '═' : '-', width - 2);
        Assert.StartsWith(unicode ? $"╔{rule}╗" : $"+{rule}+", text);
        Assert.Contains(unicode ? $"╚{rule}╝" : $"+{rule}+", text);
        Assert.Contains(unicode ? "║" : "|", text);
        Assert.Contains((unicode ? "◆" : "*") + "  L O L   W A T C H", text);
        Assert.Contains(Title, text);
        Assert.DoesNotContain('\x1b', text);
    }

    [Fact]
    public void BannerAndPanelKeepTheBackgroundThroughTheLastCellAndResetBeforeMoving()
    {
        using var output = new StringWriter();
        var ui = Terminal(output);
        ui.Banner(owner: true);
        using var observation = ui.BeginObservation("Joueur#EUW");
        ui.ShowStatus("Queued");
        var text = output.ToString();
        Assert.Contains("LoL Watch — agent local EUW", text);
        Assert.Contains("◆", text);
        Assert.Contains("\x1b[38;5;179m", text);
        Assert.Contains("\x1b[38;5;223m", text);
        Assert.Contains("\x1b[38;5;245m", text);
        var lines = text.Split(output.NewLine);
        Assert.Equal(8, lines.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            // The live bottom border is followed by a cursor return, not a newline.
            var line = lines[i].Split('\r')[0];
            Assert.StartsWith(Background, line);
            Assert.EndsWith(Reset, line);
            Assert.DoesNotContain(Reset, line[..^Reset.Length]);
            Assert.Equal(i < 4 ? 60 : 64, VisibleText(line).Length);
        }
    }

    [Fact]
    public void StandaloneMessagesUseTheContrastingPaletteWithoutABackground()
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var ui = new ConsoleUi(output, new(true, true, true, true, 80), errors);
        ui.Success("Terminé.");
        ui.Error("Échec.");
        ui.WriteLine("Code valable jusqu'à 18:30", ConsoleUi.Tone.Gold);
        ui.WriteLine("Information.", ConsoleUi.Tone.Cyan);
        ui.WriteLine("Texte brut.");
        ui.Error("Accès refusé.", standardError: true);
        var text = output.ToString();
        Assert.Contains("\x1b[38;5;28m✔ Terminé." + Reset, text);
        Assert.Contains("\x1b[38;5;160m✖ Échec." + Reset, text);
        Assert.Contains("\x1b[38;5;136mCode valable", text);
        Assert.Contains("\x1b[38;5;30mInformation.", text);
        Assert.EndsWith(output.NewLine + "Texte brut." + output.NewLine, text);
        Assert.DoesNotContain("48;5;", text);
        Assert.Equal("\x1b[38;5;160m✖ Accès refusé." + Reset + errors.NewLine, errors.ToString());
    }

    [Theory]
    [InlineData("Mission 0123456789abcdef0123456789abcdef : start acceptée.")]
    [InlineData("Demande envoyée. Attends la fin de l’observation.")]
    public void SuccessDuringObservationClosesTheFrameAfterTheSymbolAndMessage(string message)
    {
        using var output = new StringWriter();
        var ui = Terminal(output);
        using var observation = ui.BeginObservation("Joueur#EUW");
        ui.ShowStatus("Starting");
        output.GetStringBuilder().Clear();
        ui.Success(message);
        var line = output.ToString().Split(output.NewLine)[0];
        Assert.Contains(Background, line);
        Assert.Contains("\x1b[38;5;42m✔ " + message, line);
        Assert.EndsWith("│" + Reset, line);
        Assert.Equal(("│  ✔ " + message).PadRight(63) + "│", VisibleText(line));
    }

    [Fact]
    public void PanelFramesMessagesBeforeTheFirstStatusAndKeepsWrappedTextIntact()
    {
        using var output = new StringWriter();
        var ui = Terminal(output);
        var message = new string('É', 80);
        using (ui.BeginObservation("Joueur#EUW"))
        {
            ui.WriteLine("Information.");
            ui.Error(message);
        }
        var lines = output.ToString().Split(output.NewLine);
        Assert.Equal("│  Information.".PadRight(63) + "│", VisibleText(lines[1]));
        Assert.StartsWith(Background, lines[2]);
        Assert.Contains("\x1b[38;5;203m✖ " + message, lines[2]);
        Assert.EndsWith(Reset, lines[2]);
        Assert.Equal("│  ✖ " + message, VisibleText(lines[2]));
        Assert.EndsWith("┘" + Reset, lines[3]);
    }

    [Theory]
    [InlineData("Queued", "Session en attente.", 179, true)]
    [InlineData("Resuming", "Reprise du suivi de l’observation.", 179, true)]
    [InlineData("Starting", "Démarrage du spectateur et de la diffusion…", 44, true)]
    [InlineData("Streaming", "Diffusion en cours. Scanne le QR avec ton téléphone.", 42, true)]
    [InlineData("Stopping", "Arrêt demandé. Attends la confirmation.", 179, false)]
    [InlineData("Completed", "Observation terminée.", 42, false)]
    [InlineData("Failed", "Échec. Vérifie OBS et le jeu. Si nécessaire, saisis S puis Entrée pour demander l’arrêt.", 203, false)]
    [InlineData("Other", "État inconnu. Vérifie la page de la session.", 203, true)]
    public void StatusPreservesTheMessageAndOffersStopOnlyWhenAvailable(string state, string message, int color, bool canStop)
    {
        using var output = new StringWriter();
        var ui = Terminal(output);
        using var observation = ui.BeginObservation("Été ici#EUW");
        ui.ShowStatus(state);
        var text = output.ToString();
        Assert.Contains("Été ici#EUW", text);
        Assert.Matches($"\x1b\\[38;5;{color}m[ │]*●", text);
        Assert.Contains(message, text);
        if (canStop) Assert.Contains("[S]", text);
        else Assert.DoesNotContain("[S]", text);

        using var log = new StringWriter();
        var redirected = new ConsoleUi(log, new ConsoleUi.Capabilities(false, true, true, true, 80));
        redirected.Banner();
        using (redirected.BeginObservation("Été ici#EUW"))
        {
            redirected.ShowStatus(state);
            redirected.Tick();
        }
        redirected.Error("Erreur.");
        redirected.Success("Succès.");
        var hint = canStop ? StopHint + log.NewLine : "";
        Assert.DoesNotContain('\x1b', log.ToString());
        Assert.Equal($"{Title}{log.NewLine}{message}{log.NewLine}{hint}Erreur.{log.NewLine}Succès.{log.NewLine}", log.ToString());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void NoColorOrNoAnsiKeepsLongTextIntactWithoutEscapeSequencesOrAnimation(bool color, bool ansi)
    {
        using var output = new StringWriter();
        var ui = new ConsoleUi(output, new ConsoleUi.Capabilities(true, color, ansi, true, 40));
        var player = new string('É', 64) + "#EUW";
        ui.Banner();
        using (ui.BeginObservation(player))
        {
            ui.ShowStatus("Queued");
            ui.Tick();
            ui.Success("Terminé.");
            ui.ShowStatus("Streaming");
        }
        var text = output.ToString();
        Assert.Contains($"┌─ {player}{output.NewLine}", text);
        Assert.Contains("│  ✔ Terminé.".PadRight(39) + "│" + output.NewLine, text);
        Assert.Contains($"Diffusion en cours. Scanne le QR avec ton téléphone.{output.NewLine}", text);
        Assert.DoesNotContain('\x1b', text);
        Assert.DoesNotMatch("[◐◓◑◒]", text);
    }

    [Fact]
    public void RedirectedErrorsStayPlainEvenWhenThePanelIsInteractive()
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var ui = new ConsoleUi(output, new(true, true, true, true, 80), errors, errorRedirected: true);
        ui.Error("Accès refusé.", standardError: true);
        Assert.Equal("Accès refusé." + errors.NewLine, errors.ToString());
        Assert.Empty(output.ToString());
    }

    [Fact]
    public void AWorkerMessageRestoresOnlyTheCurrentPromptAndVisibleInput()
    {
        using var output = new StringWriter();
        var ui = Terminal(output);
        using (ui.BeginInput("Riot ID : "))
        {
            ui.Echo('É');
            ui.Echo('x');
            ui.Echo('\b');
            ui.WriteLine("Mission acceptée.");
            Assert.EndsWith("Riot ID : É", output.ToString());
        }
        using (ui.BeginInput("Code : "))
        {
            output.GetStringBuilder().Clear();
            ui.WriteLine("Mission acceptée.");
            Assert.Equal($"{output.NewLine}Mission acceptée.{output.NewLine}Code : ", output.ToString());
        }
    }

    [Fact]
    public async Task WorkerMessageIsInsertedBetweenErasingAndRedrawingTheLiveStatus()
    {
        using var output = new StringWriter();
        var ui = Terminal(output);
        using var observation = ui.BeginObservation("Joueur#EUW");
        ui.ShowStatus("Starting");
        output.GetStringBuilder().Clear();
        await Task.Run(() => ui.WriteLine("Mission acceptée."));
        var parts = output.ToString().Split("Mission acceptée.");
        Assert.Collection(parts,
            before => Assert.Contains("\r\x1b[2K", before),
            after =>
            {
                Assert.Contains("Démarrage du spectateur et de la diffusion…", after);
                Assert.Contains(StopHint, after);
            });
    }

    [Theory]
    [InlineData(true, "Queued", "◐◓◑◒")]
    [InlineData(false, "Starting", "|/-\\")]
    public void InputPausesTheSpinnerAndOnlyActiveStartupStatesAnimate(bool unicode, string state, string frames)
    {
        using var output = new StringWriter();
        var ui = Terminal(output, unicode);
        var buffer = output.GetStringBuilder();
        using (ui.BeginObservation("Joueur#EUW"))
        {
            ui.ShowStatus(state);
            Assert.Contains((unicode ? "● " : "* ") + frames[0], output.ToString());
            using (ui.BeginInput("Code : "))
            {
                buffer.Clear();
                ui.Tick();
                Assert.Empty(output.ToString());
                ui.WriteLine("Mission acceptée.");
                Assert.DoesNotContain(frames[0], output.ToString());
                Assert.DoesNotContain("[S]", output.ToString());
            }
            Assert.Contains("[S]", output.ToString());
            foreach (var frame in frames.Skip(1))
            {
                buffer.Clear();
                ui.Tick();
                Assert.Contains(frame, output.ToString());
                Assert.Contains(Background, output.ToString());
                Assert.EndsWith(Reset + "\r", output.ToString());
            }
        }
        buffer.Clear();
        ui.Tick();
        Assert.Empty(output.ToString());
    }

    [Fact]
    public void StreamingReplacesStartupInPlaceAndStopHidesTheReminder()
    {
        using var output = new StringWriter();
        var ui = Terminal(output);
        using var observation = ui.BeginObservation("Joueur#EUW");
        ui.ShowStatus("Starting");
        output.GetStringBuilder().Clear();
        ui.ShowStatus("Streaming");
        Assert.Contains("\r\x1b[2K", output.ToString());
        Assert.Contains(Background, output.ToString());
        Assert.Contains("│" + Reset + "\r\x1b[B", output.ToString());
        Assert.DoesNotContain('\n', output.ToString());
        output.GetStringBuilder().Clear();
        ui.Tick();
        Assert.Empty(output.ToString());
        ui.StopRequested();
        ui.Success("Demande envoyée. Attends la fin de l’observation.");
        Assert.Contains("Diffusion en cours.", output.ToString());
        Assert.DoesNotContain("[S]", output.ToString());
    }
}
