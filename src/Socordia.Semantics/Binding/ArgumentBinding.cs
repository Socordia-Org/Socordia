namespace Socordia.Semantics.Binding;

/// <summary>
/// For each source argument in order: the parameter it binds to and whether it is a regular parameter, one element
/// packed into the params array, or the whole params array itself.
/// </summary>
public sealed class ArgumentBinding
{
    /// <summary>
    /// Creates an argument binding.
    /// </summary>
    /// <param name="parameterOf">For each argument, the index of the parameter it binds to.</param>
    /// <param name="kinds">For each argument, how it binds to its parameter.</param>
    /// <param name="parameterCount">The number of declared parameters of the callable.</param>
    public ArgumentBinding(int[] parameterOf, ArgumentBindingKind[] kinds, int parameterCount)
    {
        ParameterOf = parameterOf;
        Kinds = kinds;
        ParameterCount = parameterCount;
    }

    /// <summary>For each source argument, the index of the parameter it binds to, or -1 when unbound.</summary>
    public int[] ParameterOf { get; }

    /// <summary>For each source argument, how it binds to the selected callable.</summary>
    public ArgumentBindingKind[] Kinds { get; }

    /// <summary>The number of declared parameters of the callable.</summary>
    public int ParameterCount { get; }
}
