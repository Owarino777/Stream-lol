namespace LoLWatch.Agent.Presentation;

internal static class ConsoleStyle
{
    internal static void WriteLine(string message, ConsoleColor? color, bool standardError = false)
    {
        var output = standardError ? Console.Error : Console.Out;
        if (color is null || Console.IsOutputRedirected || (standardError && Console.IsErrorRedirected)
            || Environment.GetEnvironmentVariable("NO_COLOR") is not null)
        {
            output.WriteLine(message);
            return;
        }

        Console.ForegroundColor = color.Value;
        try { output.WriteLine(message); }
        finally { Console.ResetColor(); }
    }
}
