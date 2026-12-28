namespace Socordia.Semantics.Symbols;

/// <summary>
/// The outcome of a binding query. A query over incomplete code still returns partial information: an error never
/// throws and only marks the result as incomplete or failed.
/// </summary>
public enum BindingResult
{
    /// <summary>The query resolved completely.</summary>
    Success,

    /// <summary>The query resolved the known part, but the code is incomplete.</summary>
    Incomplete,

    /// <summary>The query failed to bind the construct.</summary>
    Error,

    /// <summary>More than one candidate matched equally well.</summary>
    Ambiguous
}
