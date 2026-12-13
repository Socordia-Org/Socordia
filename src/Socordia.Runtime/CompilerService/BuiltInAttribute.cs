namespace Socordia.Core.CompilerService;

// Asks the compiler for a built-in behaviour by name, for example `@BuiltIn("defer")` on a macro whose expansion runs
// when the enclosing block is left, or `@BuiltIn("debug_only")` for one dropped outside a debug build. One attribute
// carries every such behaviour, so a new one needs only a new name.
[AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
public class BuiltInAttribute : Attribute
{
    public BuiltInAttribute(string name)
    {
        Name = name;
    }

    public string Name { get; }
}
