namespace Socordia.CodeAnalysis.AST.Declarations;

// The destructor releases the instance deterministically. It is an ordinary method, not a finalizer, so it runs
// when the program calls it and never on its own.
public class DestructorDefinition(Signature signature, Block? body) : FunctionDefinition(signature, false, body);
