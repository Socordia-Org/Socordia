using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// A diagnostic at a span. Data carries analyzer-specific information a fix needs, such as the namespace to import.
// Node is the declaration the finding is about, so a fix can read its signature without searching the tree again.
// Payload carries a typed plan for fixes that need more than one string.
public sealed record Finding(DiagnosticDescriptor Descriptor, string Message, (int Start, int End) Span, string? Data,
    AstNode? Node = null, object? Payload = null);
