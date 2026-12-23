namespace Socordia.Semantics.Symbols;

/// <summary>
/// Limits the symbols that a completion query returns.
/// </summary>
public enum CompletionFilter
{
    /// <summary>All visible symbols.</summary>
    All,

    /// <summary>Only type symbols.</summary>
    Types,

    /// <summary>Only value symbols such as variables, fields and properties.</summary>
    Values,

    /// <summary>Only callable symbols such as functions and methods.</summary>
    Functions
}
