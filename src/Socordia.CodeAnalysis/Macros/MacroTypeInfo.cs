namespace Socordia.CodeAnalysis.Macros;

// What the compile-time evaluator knows about an argument's type. The name always comes from the caller; members and
// interfaces are optional because the caller's type system supplies them, and a test that only knows a type name can
// leave them unknown.
public sealed class MacroTypeInfo
{
    public MacroTypeInfo(string name, IEnumerable<string>? members = null, IEnumerable<string>? interfaces = null)
    {
        Name = name;
        Members = members is null ? null : new HashSet<string>(members, StringComparer.Ordinal);
        Interfaces = interfaces is null ? null : new HashSet<string>(interfaces, StringComparer.Ordinal);
    }

    public string Name { get; }

    // The names of the fields, methods and properties the type has, including inherited ones, or null when unknown.
    public IReadOnlySet<string>? Members { get; }

    // The names of the interfaces the type implements, or null when unknown.
    public IReadOnlySet<string>? Interfaces { get; }

    public static MacroTypeInfo FromName(string name) => new(name);
}
