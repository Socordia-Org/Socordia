namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A type as a script sees it.
internal sealed record ReflectedType(bool IsReference, bool IsStruct, IReadOnlyList<ReflectedMember> Members,
    IReadOnlyList<ReflectedConstructor> Constructors, IReadOnlyList<string> BaseTypes,
    IReadOnlyList<string>? Operators = null, bool HasIndexer = false);
