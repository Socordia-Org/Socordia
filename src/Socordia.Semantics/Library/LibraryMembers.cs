namespace Socordia.Semantics.Library;

// The members of a library type: what a call can name on an instance and on the type itself, and the values - the
// properties and fields - that a source reads there.
public sealed record LibraryMembers(
    IReadOnlySet<string> InstanceMethods,
    IReadOnlySet<string> StaticMethods,
    IReadOnlySet<string> InstanceValues,
    IReadOnlySet<string> StaticValues,
    IReadOnlySet<string>? StaticProperties = null,
    IReadOnlySet<string>? InstanceProperties = null);
