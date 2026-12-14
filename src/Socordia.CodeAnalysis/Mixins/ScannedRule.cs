namespace Socordia.CodeAnalysis.Mixins;

// A `$rule(side, Type, …) { … }` block as it stands in the source: its side, the declared types it fits, and the code
// as text. The model builder reads that text into fragments.
public sealed record ScannedRule(string Side, IReadOnlyList<string> Types, string Code);