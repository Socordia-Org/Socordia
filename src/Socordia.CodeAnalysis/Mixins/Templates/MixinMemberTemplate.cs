using Socordia.CodeAnalysis.Mixins.Templates.Syntax;

namespace Socordia.CodeAnalysis.Mixins.Templates;

// A member the mixin generates, as the kind a tool shows and the fragments it is written as. Graph is the member's
// syntax tree as a graph of nodes and placeholders, when the parser kept everything the expansion needs; it is null
// when the member has to be rendered as text, such as one with a `$fields` block or a `$code` placeholder.
public sealed record MixinMemberTemplate(string Kind, IReadOnlyList<TemplateFragment> Body, TemplateSyntax? Graph = null);