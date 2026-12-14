namespace Socordia.LSP.Configuration;

// The severity a diagnostic has in a file, as the .editorconfig sets it. The levels follow Roslyn's: none hides the
// diagnostic everywhere, silent hides it from the Problems panel but keeps its code fixes, and the rest are shown.
public enum ConfiguredSeverity
{
    None,
    Silent,
    Suggestion,
    Warning,
    Error
}