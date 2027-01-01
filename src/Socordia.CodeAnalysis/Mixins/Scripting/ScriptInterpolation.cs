namespace Socordia.CodeAnalysis.Mixins.Scripting;

// `$name`, `$function(...)` or `$(expression)` inside code.
internal sealed record ScriptInterpolation(string Expression) : ScriptNode;
