namespace Socordia.Semantics.Binding;

/// <summary>
/// The reason an argument list cannot bind to one candidate callable.
/// </summary>
public enum ArgumentBindingFailureKind
{
    /// <summary>A named argument does not match any parameter name.</summary>
    UnknownName,

    /// <summary>Two arguments bind to the same parameter.</summary>
    DuplicateParameter,

    /// <summary>A positional argument appears after a named argument.</summary>
    PositionalAfterNamed,

    /// <summary>The call supplies more arguments than the callable accepts.</summary>
    TooManyArguments,

    /// <summary>A required parameter receives no argument.</summary>
    MissingRequired,

    /// <summary>A named argument was used but the callable's parameters have no names.</summary>
    ParameterNamesMissing
}
