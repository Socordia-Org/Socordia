namespace Socordia.CodeAnalysis.AST.Declarations;

// The `for` kinds of a mixin that an `implement` block on a type of another assembly includes. They are checked once
// the foreign type is resolved, because its kind is only known then.
public sealed record MixinTargetKinds(string MixinName, List<string> Kinds);
