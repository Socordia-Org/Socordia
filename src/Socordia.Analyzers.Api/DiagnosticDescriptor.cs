using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// Category groups related rules, so an .editorconfig can set the severity of all of them at once. DefaultLevel is used
// when no .editorconfig sets the rule; without it the level follows Severity.
public sealed record DiagnosticDescriptor(string Id, string Title, MessageSeverity Severity, string? Category = null,
    ConfiguredSeverity? DefaultLevel = null);
