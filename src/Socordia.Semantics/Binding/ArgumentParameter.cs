namespace Socordia.Semantics.Binding;

// One parameter of a callable as the shared argument binder needs it: its optional source name, whether a call has to
// provide it, and whether it is the trailing params parameter that can absorb any number of positional arguments.
public sealed class ArgumentParameter
{
    public ArgumentParameter(string? name, bool isRequired, bool isParams = false)
    {
        Name = name;
        IsRequired = isRequired;
        IsParams = isParams;
    }

    public string? Name { get; }
    public bool IsRequired { get; }
    public bool IsParams { get; }
}
