namespace Socordia.Semantics.Binding;

/// <summary>
/// One parameter of a callable as the shared argument binder needs it: its optional source name, whether a call has to
/// provide it, and whether it is the trailing params parameter that can absorb any number of positional arguments.
/// </summary>
public sealed class ArgumentParameter
{
    /// <summary>
    /// Creates a parameter description for the argument binder.
    /// </summary>
    /// <param name="name">The source name of the parameter, when it has one.</param>
    /// <param name="isRequired">Whether a call has to provide the parameter.</param>
    /// <param name="isParams">Whether the parameter is the trailing <c>params</c> parameter.</param>
    public ArgumentParameter(string? name, bool isRequired, bool isParams = false)
    {
        Name = name;
        IsRequired = isRequired;
        IsParams = isParams;
    }

    /// <summary>The source name of the parameter, when it has one.</summary>
    public string? Name { get; }

    /// <summary>Whether a call has to provide an argument for the parameter.</summary>
    public bool IsRequired { get; }

    /// <summary>Whether the parameter is the trailing <c>params</c> parameter.</summary>
    public bool IsParams { get; }
}
