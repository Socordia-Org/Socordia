using Socordia.CodeAnalysis.Mixins.Templates.Syntax;

namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$let name = $quote { … };` or `$const name = $quote { … };`: the body is a template fragment that `$splice(name)`
// inserts as structured code. The quotes are read once and can be spliced repeatedly.
public sealed record TemplateQuoteBinding(string Name, bool IsConst, IReadOnlyList<TemplateFragment> Body,
    TemplateSyntax? Graph = null) : TemplateFragment;
