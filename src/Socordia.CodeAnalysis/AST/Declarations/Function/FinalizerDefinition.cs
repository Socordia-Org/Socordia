namespace Socordia.CodeAnalysis.AST.Declarations;

// A finalizer runs when the garbage collector collects the instance. It is its own kind so it can be emitted as
// the runtime's Finalize override instead of a callable method.
public class FinalizerDefinition(Signature signature, Block? body) : FunctionDefinition(signature, false, body);
