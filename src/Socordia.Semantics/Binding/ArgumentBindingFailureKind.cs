namespace Socordia.Semantics.Binding;

// The reason an argument list cannot bind to one candidate callable.
public enum ArgumentBindingFailureKind
{
    UnknownName,
    DuplicateParameter,
    PositionalAfterNamed,
    TooManyArguments,
    MissingRequired,
    ParameterNamesMissing
}
