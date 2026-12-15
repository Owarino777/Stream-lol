using System.Runtime.InteropServices;
using System.Text;

namespace LoLWatch.Agent.Presentation;

internal sealed class ConsoleUi(TextWriter output, ConsoleUi.Capabilities capabilities,
    TextWriter? error = null, bool errorRedirected = false, TimeProvider? clock = null)
{
    internal readonly record struct Capabilities(bool Interactive, bool Color, bool Ansi, bool Unicode, int Columns);
    internal enum Tone { Gold, LightGold, Cyan, Green, Red, Grey }

    private static readonly Lazy<ConsoleUi> Terminal = new(CreateTerminal);
    internal static ConsoleUi Current => Terminal.Value;

    private static ConsoleUi CreateTerminal()
    {
        var interactive = !Console.IsOutputRedirected;
        var color = interactive && Environment.GetEnvironmentVariable("NO_COLOR") is null
            && !string.Equals(Environment.GetEnvironmentVariable("TERM"), "dumb", StringComparison.OrdinalIgnoreCase);
        var unicode = Environment.GetEnvironmentVariable("LOLWATCH_ASCII") != "1";
        var ansi = color;
        var columns = 0;
        try { Console.OutputEncoding = Encoding.UTF8; }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException) { unicode = false; }
        if (interactive)
        {
            try { columns = Console.WindowWidth; }
            catch (Exception ex) when (ex is IOException or NotSupportedException) { }
            if (OperatingSystem.IsWindows())
            {
                ansi = color && EnableWindowsAnsi();
                try { Console.Title = "LoL Watch"; }
                catch (IOException) { }
            }
            else if (ansi) Console.Out.Write("\x1b]0;LoL Watch\a");
        }
        return new ConsoleUi(Console.Out, new(interactive, color, ansi, unicode, columns),
            Console.Error, Console.IsErrorRedirected, TimeProvider.System);
    }

    private static bool EnableWindowsAnsi()
    {
        const int stdout = -11;
        const uint enableVirtualTerminalProcessing = 0x0004;
        // A full-width border must not advance twice when followed by CR/LF.
        const uint disableNewlineAutoReturn = 0x0008;
        var handle = GetStdHandle(stdout);
        if (!GetConsoleMode(handle, out var original)) return false;
        var mode = original | enableVirtualTerminalProcessing | disableNewlineAutoReturn;
        if (mode == original) return true;
        if (!SetConsoleMode(handle, mode)) return false;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            if (GetConsoleMode(handle, out var current) && current == mode)
                SetConsoleMode(handle, original);
        };
        return true;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int handle);
    [DllImport("kernel32.dll")]
    private static extern bool GetConsoleMode(nint handle, out uint mode);
    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleMode(nint handle, uint mode);

    private readonly Lock _gate = new();
    private readonly int _columns = capabilities.Columns > 0 ? capabilities.Columns : 60;
    // A start confirmation with the full mission ID fits between the borders at 64 columns.
    private int PanelWidth => Math.Clamp(_columns, 40, 64);
    internal bool Interactive => capabilities.Interactive;
    private bool Live => Interactive && capabilities.Color && capabilities.Ansi;
    private bool Unicode => capabilities.Unicode;

    internal string Indent(string text)
    {
        if (!Interactive) return text;
        const string margin = "  ";
        return (text.StartsWith('\n') ? "" : margin) + text.Replace("\n", Environment.NewLine + margin);
    }

    private void Text(TextWriter writer, string text, Tone? tone, bool card = false)
    {
        if (!Interactive || !capabilities.Color || tone is null)
        {
            writer.Write(text);
            return;
        }
        var (index, color) = tone switch
        {
            Tone.LightGold when card => (223, ConsoleColor.Yellow),
            Tone.Gold or Tone.LightGold => (card ? 179 : 136, ConsoleColor.DarkYellow),
            Tone.Cyan => card ? (44, ConsoleColor.Cyan) : (30, ConsoleColor.DarkCyan),
            Tone.Green => card ? (42, ConsoleColor.Green) : (28, ConsoleColor.DarkGreen),
            Tone.Red => card ? (203, ConsoleColor.Red) : (160, ConsoleColor.DarkRed),
            _ => (245, ConsoleColor.DarkGray)
        };
        if (Live)
        {
            writer.Write($"\x1b[38;5;{index}m{text}");
            if (!card) writer.Write("\x1b[0m");
        }
        else if (OperatingSystem.IsWindows() && (writer == Console.Out || writer == Console.Error))
        {
            Console.ForegroundColor = color;
            try { writer.Write(text); }
            finally { Console.ResetColor(); }
        }
        else writer.Write(text);
    }

    private int CardText(string text, Tone? tone = Tone.Gold, string? prefix = null, string? suffix = null)
    {
        var length = (prefix?.Length ?? 0) + text.Length + (suffix?.Length ?? 0);
        if (Live)
        {
            output.Write("\x1b[48;5;234m");
            tone ??= Tone.LightGold;
        }
        if (prefix is not null) Text(output, prefix, Tone.Gold, card: true);
        Text(output, text, tone, card: true);
        if (suffix is not null) Text(output, suffix, Tone.Gold, card: true);
        if (Live)
        {
            // Wrapping at the bottom of the screen can paint the unused cells of the new row.
            if (length > _columns && length % _columns != 0) output.Write("\x1b[49m\x1b[K");
            output.Write("\x1b[0m");
        }
        return length;
    }

    internal void Banner(bool owner = false)
    {
        var title = owner ? "LoL Watch — agent local EUW" : "LoL Watch — observation d’un ami EUW";
        if (!Interactive)
        {
            WriteLine(title);
            return;
        }
        WriteMessage(() =>
        {
            var width = Math.Clamp(_columns, 40, 60);
            var rule = new string(Unicode ? '═' : '-', width - 2);
            var side = Unicode ? '║' : '|';
            var logo = Unicode ? "◆" : "*";
            CardText(Unicode ? $"╔{rule}╗" : $"+{rule}+");
            output.WriteLine();
            CardText($"{side}  {logo}  L O L   W A T C H".PadRight(width - 1) + side);
            output.WriteLine();
            CardText(title.PadRight(width - 4), Tone.LightGold, $"{side}  ", side.ToString());
            output.WriteLine();
            CardText(Unicode ? $"╚{rule}╝" : $"+{rule}+");
            output.WriteLine();
        });
    }

    internal void Success(string message) => WriteLine(message, Tone.Green, symbol: Unicode ? "✔" : "+");
    internal void Error(string message, bool standardError = false) =>
        WriteLine(message, Tone.Red, standardError, Unicode ? "✖" : "!");

    internal void WriteLine(string message = "", Tone? tone = null, bool standardError = false, string? symbol = null)
    {
        var writer = standardError ? error ?? output : output;
        if (standardError && errorRedirected)
        {
            lock (_gate) writer.WriteLine(message);
            return;
        }
        WriteMessage(() =>
        {
            if (Interactive && symbol is not null) message = $"{symbol} {message}";
            if (_observing && _prompt is null && !standardError) PanelRow(message, tone);
            else Text(writer, message, tone);
            writer.WriteLine();
        });
    }

    private void WriteMessage(Action write)
    {
        lock (_gate)
        {
            if (_prompt is not null && Interactive) output.WriteLine();
            else if (_rows > 0) ClearBody();
            write();
            if (_prompt is not null && Interactive) output.Write(_prompt);
            else if (_status is not null && Live) DrawBody();
        }
    }

    private sealed class Scope(Action end) : IDisposable
    {
        public void Dispose() => end();
    }

    private string? _prompt;

    internal string? ReadLine(string prompt)
    {
        using var input = BeginInput(prompt, newLine: false);
        return Console.ReadLine();
    }

    internal IDisposable BeginInput(string prompt, bool newLine = true)
    {
        lock (_gate)
        {
            if (_rows > 0) ClearBody();
            _prompt = prompt;
            UpdateTimer();
            output.Write(prompt);
        }
        return new Scope(() =>
        {
            lock (_gate)
            {
                if (newLine) output.WriteLine();
                _prompt = null;
                if (_status is not null && Live) DrawBody();
                UpdateTimer();
            }
        });
    }

    // Only the visible Riot ID is echoed. Masked input never enters the renderer.
    internal void Echo(char key)
    {
        lock (_gate)
        {
            if (key == '\b')
            {
                _prompt = _prompt![..^1];
                output.Write("\b \b");
            }
            else
            {
                _prompt += key;
                output.Write(key);
            }
        }
    }

    private const string StopHint = "Appuie sur S pour arrêter l'observation.";
    private const string CameraHint = "[1-0] joueurs  [C] caméra  [H] aide";
    private sealed record Status(string Message, Tone Color, bool CanStop, bool Spin);
    private bool _observing;
    private bool _cameraAvailable;
    private Status? _status;
    private ITimer? _timer;
    private int _frame;
    private int _rows;
    private string Spinner => Unicode ? "◐◓◑◒" : "|/-\\";
    private string Bottom => Unicode
        ? $"└{new string('─', PanelWidth - 2)}┘"
        : $"+{new string('-', PanelWidth - 2)}+";

    private int PanelRow(string text, Tone? tone)
    {
        var side = Unicode ? "│  " : "|  ";
        var length = side.Length + text.Length;
        var suffix = length < PanelWidth ? new string(' ', PanelWidth - 1 - length) + (Unicode ? '│' : '|') : null;
        return CardText(text, tone, side, suffix);
    }

    internal IDisposable BeginObservation(string player)
    {
        lock (_gate)
        {
            if (Interactive)
            {
                var header = (Unicode ? "┌─ " : "+- ") + player;
                if (header.Length < PanelWidth - 1) header += " ";
                if (header.Length < PanelWidth)
                    header = header.PadRight(PanelWidth - 1, Unicode ? '─' : '-') + (Unicode ? '┐' : '+');
                CardText(header);
                output.WriteLine();
                _observing = true;
            }
        }
        return new Scope(EndObservation);
    }

    internal void ShowStatus(string state, bool stopRequested = false)
    {
        (string message, Tone tone) = state switch
        {
            "Queued" => ("Session en attente.", Tone.Gold),
            "Resuming" => ("Reprise du suivi de l’observation.", Tone.Gold),
            "Starting" => ("Démarrage du spectateur et de la diffusion…", Tone.Cyan),
            "Streaming" => ("Diffusion en cours. Scanne le QR avec ton téléphone.", Tone.Green),
            "Stopping" => ("Arrêt demandé. Attends la confirmation.", Tone.Gold),
            "Completed" => ("Observation terminée.", Tone.Green),
            "Failed" => ("Échec. Vérifie OBS et le jeu. Si nécessaire, saisis S puis Entrée pour demander l’arrêt.", Tone.Red),
            _ => ("État inconnu. Vérifie la page de la session.", Tone.Red)
        };
        var canStop = !stopRequested && state is not ("Stopping" or "Completed" or "Failed");
        lock (_gate)
        {
            _cameraAvailable = false;
            if (!Interactive)
            {
                output.WriteLine(message);
                if (canStop) output.WriteLine(StopHint);
                return;
            }
            _frame = 0;
            var spin = Live && canStop && state is "Queued" or "Starting";
            _status = new Status(message, tone, canStop, spin);
            if (_prompt is null) DrawBody();
            UpdateTimer();
        }
    }

    internal void SetCameraAvailable(bool available)
    {
        lock (_gate)
        {
            if (_cameraAvailable == available) return;
            _cameraAvailable = available;
            if (Live && _status is not null && _prompt is null) DrawBody();
            else if (available && !Interactive) output.WriteLine(CameraHint);
            else if (available && !Live && _observing)
            {
                PanelRow(CameraHint, Tone.Grey);
                output.WriteLine();
            }
        }
    }

    internal void ShowCameraHelp() => WriteMessage(() =>
    {
        Row("[1-5] bleus  [6-0] rouges  [C] changer de caméra");
        Row("[L] détacher ou rattacher la caméra");
        Row("[Espace] pause ou reprise  [←/→] reculer ou avancer de 10 s");
        Row("[+/-] vitesse ×2 ou ÷2  [I] interface  [T] scores");
        Row("[M] mini-carte  [B] vie des champions  [F] brouillard");
        Row("[H] aide  [S] arrêter l'observation");

        void Row(string message)
        {
            if (_observing) PanelRow(message, Tone.LightGold);
            else output.Write(message);
            output.WriteLine();
        }
    });

    internal void StopRequested()
    {
        lock (_gate)
        {
            _cameraAvailable = false;
            if (_status is not null) _status = _status with { CanStop = false, Spin = false };
            UpdateTimer();
        }
    }

    private void UpdateTimer()
    {
        _timer?.Dispose();
        _timer = null;
        if (_prompt is not null || _status is not { Spin: true }) return;
        var interval = TimeSpan.FromMilliseconds(150);
        _timer = clock?.CreateTimer(_ => Tick(), null, interval, interval);
    }

    internal void Tick()
    {
        lock (_gate)
        {
            if (_prompt is not null || _status is not { Spin: true }) return;
            try
            {
                _frame = (_frame + 1) % Spinner.Length;
                output.Write("\r\x1b[5C");
                CardText(Spinner[_frame].ToString(), _status.Color);
                output.Write('\r');
            }
            catch (IOException)
            {
                // A closed terminal must not terminate the worker from a timer callback.
                _timer?.Dispose();
            }
        }
    }

    private void ClearBody()
    {
        output.Write("\r\x1b[2K");
        for (var i = 0; i < _rows; i++) output.Write("\x1b[B\x1b[2K");
        output.Write($"\x1b[{_rows}A");
        _rows = 0;
    }

    // Park the cursor on the status row. Reuse existing rows, including wrapped
    // text, and only scroll when a longer message needs more room at the bottom.
    private void DrawBody()
    {
        var status = _status!;
        var previousRows = _rows;
        if (previousRows > 0) ClearBody();
        var dot = Unicode ? "● " : "* ";
        var line = dot + (status.Spin ? $"{Spinner[_frame]} " : "") + status.Message;
        DrawRow(line, status.Color);
        if (status.CanStop) DrawRow("[S] " + StopHint, Tone.Grey);
        if (status.CanStop && _cameraAvailable) DrawRow(CameraHint, Tone.Grey);
        if (!Live) return;
        CardText(Bottom);
        _rows += (PanelWidth - 1) / _columns;
        output.Write($"\r\x1b[{_rows}A");

        void DrawRow(string text, Tone tone)
        {
            var length = PanelRow(text, tone);
            if (Live) _rows += 1 + (length - 1) / _columns;
            if (Live && _rows <= previousRows) output.Write("\r\x1b[B");
            else output.WriteLine();
        }
    }

    private void EndObservation()
    {
        lock (_gate)
        {
            _observing = false;
            _cameraAvailable = false;
            _status = null;
            UpdateTimer();
            if (_rows > 0) output.Write($"\x1b[{_rows}B");
            else if (Interactive) CardText(Bottom);
            if (Interactive) output.WriteLine();
            _rows = 0;
        }
    }
}
