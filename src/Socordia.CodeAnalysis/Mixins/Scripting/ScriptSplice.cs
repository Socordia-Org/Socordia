namespace Socordia.CodeAnalysis.Mixins.Scripting;

internal sealed record ScriptSplice(string Quote, IReadOnlyList<string> Arguments) : ScriptNode;
