using System.Text.Json;
using System.Text.Json.Serialization;
using Message = Socordia.CodeAnalysis.Parsing.Message;

namespace SocordiaC;

// The machine-readable diagnostics of `scc check --error-format json`: exactly one document with a schema version
// and the list of diagnostics. Positions are 1-based; a diagnostic without a source position has no file or line.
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
        var document = new Document(
            SchemaVersion,
            messages.Select(message => new Diagnostic(
                message.Severity.ToString().ToLowerInvariant(),
                message.Text,
                message.Document?.Name,
                message.Range?.StartLineNumber,
                message.Range?.StartColumnNumber)).ToList());

        return JsonSerializer.Serialize(document, Options);
    }

    private sealed record Document(int SchemaVersion, IReadOnlyList<Diagnostic> Diagnostics);

    private sealed record Diagnostic(string Severity, string Text, string? File, int? Line, int? Column);
}
