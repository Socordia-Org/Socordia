namespace Socordia.CodeAnalysis.Mixins.Scripting;

internal sealed record ScriptDeclare(string Name, string Expression) : ScriptNode;
