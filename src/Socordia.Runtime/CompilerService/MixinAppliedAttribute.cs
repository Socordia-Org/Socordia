namespace Socordia.Core.CompilerService;

// Marks a type that a mixin was applied to with an `includes` clause. One attribute is written per mixin, so a type
// that includes `Json` and `Serialize` carries two. The name is the mixin's name without its arguments, and it lets a
// compilation that references the type find the mixin, for example to match `*:mixin:Json` in a rule.
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class MixinAppliedAttribute : Attribute
{
    public MixinAppliedAttribute(string name)
    {
        Name = name;
    }

    // The name of the mixin that was applied.
    public string Name { get; }
}
