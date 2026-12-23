namespace Socordia.Semantics.Library;

/// <summary>
/// The members of a library type: what a call can name on an instance and on the type itself, and the values - the
/// properties and fields - that a source reads there.
/// </summary>
/// <param name="InstanceMethods">The instance method names.</param>
/// <param name="StaticMethods">The static method names.</param>
/// <param name="InstanceValues">The names of instance properties and fields.</param>
/// <param name="StaticValues">The names of static properties and fields.</param>
/// <param name="StaticProperties">The subset of static values that are properties, when known.</param>
/// <param name="InstanceProperties">The subset of instance values that are properties, when known.</param>
public sealed record LibraryMembers(
    IReadOnlySet<string> InstanceMethods,
    IReadOnlySet<string> StaticMethods,
    IReadOnlySet<string> InstanceValues,
    IReadOnlySet<string> StaticValues,
    IReadOnlySet<string>? StaticProperties = null,
    IReadOnlySet<string>? InstanceProperties = null);
