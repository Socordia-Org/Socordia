using System.Text;
using MrKWatkins.Ast.Position;
using Message = Socordia.CodeAnalysis.Parsing.Message;
using MessageSeverity = Socordia.CodeAnalysis.Parsing.MessageSeverity;

namespace SocordiaC;

/// <summary>Formats compiler diagnostics for people reading stderr.</summary>
internal static class DiagnosticTextFormatter
{
    public static string Format(Message message, bool useColor = false)
    {
        var severity = message.Severity.ToString().ToLowerInvariant();
        var emphasis = useColor && !NoColor() && !Console.IsErrorRedirected;
        var label = emphasis ? $"\u001b[{Color(message.Severity)}m{severity}\u001b[0m" : severity;

        if (message.Range is not { } range || message.Document is null)
            return $"{label}: {message.Text}";

        var lineNumber = Math.Max(1, range.StartLineNumber);
        var column = Math.Max(1, range.StartColumnNumber);
        var sourceLine = SourceLine(message.Document, lineNumber);
        var underlineLength = UnderlineLength(range, sourceLine, column);
        var gutter = lineNumber.ToString().Length;
        var marker = new string(' ', Math.Max(0, column - 1)) + new string('^', underlineLength);
        var location = $"{message.Document.Name}:{lineNumber}:{column}";

        var builder = new StringBuilder();
        builder.AppendLine(location);
        builder.AppendLine($" {lineNumber.ToString().PadLeft(gutter)} | {sourceLine}");
        builder.AppendLine($" {new string(' ', gutter)} | {marker}");
        builder.Append($" {label}: {message.Text}");
        return builder.ToString();
    }

    private static bool NoColor() =>
        Environment.GetEnvironmentVariable("NO_COLOR") is not null
        || string.Equals(Environment.GetEnvironmentVariable("TERM"), "dumb", StringComparison.OrdinalIgnoreCase);

    private static int Color(MessageSeverity severity) => severity switch
    {
        MessageSeverity.Error => 31,
        MessageSeverity.Warning => 33,
        MessageSeverity.Info => 36,
        _ => 90,
    };

    private static string SourceLine(TextFile document, int lineNumber)
    {
        var lines = document.Lines;
        if (lines.Count == 0)
            return string.Empty;
        return lines[Math.Clamp(lineNumber - 1, 0, lines.Count - 1)].ToString().TrimEnd('\r', '\n');
    }

    private static int UnderlineLength(TextFilePosition range, string sourceLine, int column)
    {
        var length = Math.Max(1, range.Length);
        var available = Math.Max(1, sourceLine.Length - Math.Min(sourceLine.Length, column - 1));
        return Math.Min(length, available);
    }
}
