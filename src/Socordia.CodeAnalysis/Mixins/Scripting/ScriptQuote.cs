namespace Socordia.CodeAnalysis.Mixins.Scripting;

// `$let name = $quote(parameter: kind, ...) { code };`
internal sealed record ScriptQuote(string Name, IReadOnlyList<string> Parameters, IReadOnlyList<ScriptNode> Body);
