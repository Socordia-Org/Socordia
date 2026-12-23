namespace Socordia.Semantics.Binding;

/// <summary>
/// One reason an argument list cannot bind to a candidate callable.
/// </summary>
/// <param name="Kind">The reason the binding failed.</param>
/// <param name="ArgumentIndex">The zero-based argument index, or -1 when the failure is not tied to one argument.</param>
/// <param name="ParameterName">The parameter name involved in the failure, when there is one.</param>
public sealed record ArgumentBindingFailure(ArgumentBindingFailureKind Kind, int ArgumentIndex,
    string? ParameterName = null);
