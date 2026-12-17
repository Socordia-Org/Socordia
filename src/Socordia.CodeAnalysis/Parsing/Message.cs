using MrKWatkins.Ast.Position;

namespace Socordia.CodeAnalysis.Parsing;

public enum MessageSeverity
{
    Error, Warning, Info, Hint
}

public sealed class Message(MessageSeverity severity, string text, TextFilePosition? range)
{
    public TextFilePosition? Range { get; set; } = range;

    // Null for messages without a source position (such as an empty source file).
    public TextFile? Document { get; } = range?.File;

    public MessageSeverity Severity { get; set; } = severity;
    public string Text { get; set; } = text;

    // The rule ID of an analyzer finding, which the warning settings (NoWarn, WarningsAsErrors) match. Null otherwise.
    public string? Code { get; set; }

    public static Message Error(string message, TextFilePosition range)
    {
        return new Message(MessageSeverity.Error, message, range);
    }

    public static Message Error(string message)
    {
        return new Message(MessageSeverity.Error, message, null);
    }

    public static Message Info(string message, TextFilePosition range)
    {
        return new Message(MessageSeverity.Info, message, range);
    }

    public static Message Warning(string message, TextFilePosition range)
    {
        return new Message(MessageSeverity.Warning, message, range);
    }

    public static Message Warning(string message)
    {
        return new Message(MessageSeverity.Warning, message, null);
    }

    public override string ToString()
    {
        if (Document == null)
        {
            return Text;
        }

        return $"{Document.Name}:{Range.StartLineNumber}:{Range.StartColumnNumber} {Text}";
    }
}