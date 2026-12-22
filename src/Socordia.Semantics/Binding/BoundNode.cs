using Socordia.CodeAnalysis.AST;

namespace Socordia.Semantics.Binding;

// The declaration a name resolved to, together with the document it lives in.
internal sealed record BoundNode(CompilationUnit Unit, AstNode Node, string Name);
