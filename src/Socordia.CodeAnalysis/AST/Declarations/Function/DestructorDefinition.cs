namespace Socordia.CodeAnalysis.AST.Declarations;

// The destructor releases the instance deterministically. It is not a finalizer, so the collector never runs it;
// the compiler calls it when the declaring scope ends.
public class DestructorDefinition(Signature signature, Block? body) : FunctionDefinition(signature, false, body);
