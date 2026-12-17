using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Analysis;

namespace Socordia.LSP.Configuration;

// A finding together with the severity the file's .editorconfig gives its rule.
public sealed record ResolvedFinding(Finding Finding, ConfiguredSeverity Severity);
