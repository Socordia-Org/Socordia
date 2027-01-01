namespace Socordia.CodeAnalysis.Mixins.Scripting;

// An attribute of the type the mixin is applied to. Messages can be reported at it.
internal sealed record ReflectedAttribute(IReadOnlyList<string> Arguments, Socordia.CodeAnalysis.AST.Attribute Node);
