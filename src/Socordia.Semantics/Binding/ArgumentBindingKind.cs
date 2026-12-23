namespace Socordia.Semantics.Binding;

/// <summary>
/// How one source argument binds to the selected callable's parameter list.
/// </summary>
public enum ArgumentBindingKind
{
    /// <summary>The argument binds to a regular parameter.</summary>
    Parameter,

    /// <summary>The argument is one element packed into the trailing <c>params</c> array.</summary>
    ParamsElement,

    /// <summary>The argument is the whole trailing <c>params</c> array.</summary>
    ParamsArray
}
