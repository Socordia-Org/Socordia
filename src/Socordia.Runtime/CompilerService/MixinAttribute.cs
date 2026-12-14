namespace Socordia.Core.CompilerService;

// Marks the type a mixin declaration compiles to. The type is a marker: the members a mixin contributes are expanded
// into every type that includes it, so the mixin's own type stays empty. Tools read it to offer the mixin where an
// `includes` clause accepts one, also when the implementation only exists in a referenced library.
[AttributeUsage(AttributeTargets.Class)]
public class MixinAttribute : Attribute
{
    public MixinAttribute(MixinKinds kinds)
    {
        Kinds = kinds;
    }

    // The kinds of type the mixin applies to.
    public MixinKinds Kinds { get; }
}
