using System.Text.Json;
using System.Text.Json.Serialization;
using MrKWatkins.Ast.Position;
using Message = Socordia.CodeAnalysis.Parsing.Message;

namespace SocordiaC;

// The machine-readable diagnostics of `scc build`, `check` and `doc` with --error-format json: exactly one document
// with a schema version and the list of diagnostics. Positions are 1-based and ends are exclusive; a diagnostic without
// a source position has no file or span.
public static class DiagnosticJson
{
    public const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(IEnumerable<Message> messages)
    {
        var diagnostics = new List<Diagnostic>();
        foreach (var message in messages)
        {
            int? endLine = null;
            int? endColumn = null;
            if (message.Range is { } range)
            {
                (endLine, endColumn) = EndPosition(range);
            }

            diagnostics.Add(new Diagnostic(
                message.Code,
                message.Severity.ToString().ToLowerInvariant(),
                message.Text,
                message.Document?.Name,
                message.Range?.StartLineNumber,
                message.Range?.StartColumnNumber,
                endLine,
                endColumn));
        }

        return JsonSerializer.Serialize(new Document(SchemaVersion, diagnostics), Options);
    }

    // The end is exclusive: it is the position just after the range's last character in the source text.
    private static (int Line, int Column) EndPosition(TextFilePosition range)
    {
        var text = range.File.Text;
        var end = Math.Clamp(range.StartIndex + range.Length, 0, text.Length);
        var line = 1;
        var column = 1;

        for (var index = 0; index < end; index++)
        {
            var character = text[index];
            if (character == '\r')
            {
                if (index + 1 < end && text[index + 1] == '\n')
                {
                    index++;
                }

                line++;
                column = 1;
            }
            else if (character == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }

        return (line, column);
    }

    private sealed record Document(int SchemaVersion, IReadOnlyList<Diagnostic> Diagnostics);

    private sealed record Diagnostic(
        string? Id,
        string Severity,
        string Text,
        string? File,
        int? Line,
        int? Column,
        int? EndLine,
        int? EndColumn);
}
