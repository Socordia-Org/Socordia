namespace Socordia.CodeAnalysis.Mixins.Scripting;

internal sealed record ScriptIf(string Condition, IReadOnlyList<ScriptNode> Then, IReadOnlyList<ScriptNode> Else) : ScriptNode;
