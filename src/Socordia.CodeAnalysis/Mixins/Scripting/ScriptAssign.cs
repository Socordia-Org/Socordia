namespace Socordia.CodeAnalysis.Mixins.Scripting;

internal sealed record ScriptAssign(string Name, string Expression) : ScriptNode;
