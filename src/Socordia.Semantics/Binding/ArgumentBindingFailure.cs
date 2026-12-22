namespace Socordia.Semantics.Binding;

public sealed record ArgumentBindingFailure(ArgumentBindingFailureKind Kind, int ArgumentIndex,
    string? ParameterName = null);
