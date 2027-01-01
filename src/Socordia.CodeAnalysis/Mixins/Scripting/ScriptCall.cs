namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A statement that is evaluated for its effect, such as `$error(...);`.
internal sealed record ScriptCall(string Expression) : ScriptNode;
