namespace Socordia.Semantics.Binding;

// For each source argument in order: the parameter it binds to and whether it is a regular parameter, one element
// packed into the params array, or the whole params array itself.
public sealed class ArgumentBinding
{
    public ArgumentBinding(int[] parameterOf, ArgumentBindingKind[] kinds, int parameterCount)
    {
        ParameterOf = parameterOf;
        Kinds = kinds;
        ParameterCount = parameterCount;
    }

    public int[] ParameterOf { get; }
    public ArgumentBindingKind[] Kinds { get; }
    public int ParameterCount { get; }
}
