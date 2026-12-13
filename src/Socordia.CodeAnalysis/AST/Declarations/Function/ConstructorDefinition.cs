namespace Socordia.CodeAnalysis.AST.Declarations;

public class ConstructorDefinition(Signature signature, bool isExpressionBody, Block? body)
    : FunctionDefinition(signature, isExpressionBody, body);

// The destructor releases the instance deterministically. It is an ordinary method, not a finalizer, so it runs
// when the program calls it and never on its own.
public class DestructorDefinition(Signature signature, Block? body) : FunctionDefinition(signature, false, body);

// A finalizer runs when the garbage collector collects the instance. It is its own kind so it can be emitted as
// the runtime's Finalize override instead of a callable method.
public class FinalizerDefinition(Signature signature, Block? body) : FunctionDefinition(signature, false, body);