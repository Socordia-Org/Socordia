namespace Socordia.CodeAnalysis.Mixins.Scripting;

internal sealed record ScriptFor(string Variable, string Expression, IReadOnlyList<ScriptNode> Body) : ScriptNode;
