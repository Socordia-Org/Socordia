namespace Socordia.CodeAnalysis.Mixins;

// A field or property of a type, as a mixin sees it.
internal sealed record MixinField(string Name, string TypeName, bool IsMutable = false, bool IsStatic = false,
    string? Initializer = null);
