namespace Socordia.CodeAnalysis.AST.Statements;

// A compile-time construct the parser skipped, such as `$let` or a `$if` it cannot read. It is an EmptyNode for every
// stage that does not know mixins; a mixin graph that holds one is incomplete, unlike a plain EmptyNode, which stands
// for something that was never written.
public class SkippedPlaceholder : EmptyNode;
