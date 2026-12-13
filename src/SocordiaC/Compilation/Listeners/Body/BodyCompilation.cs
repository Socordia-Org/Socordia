using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Scoping;

namespace SocordiaC.Compilation.Listeners.Body;

public record BodyCompilation(Driver Driver, MethodDef Method, IRBuilder Builder, Scope Scope)
{
    // The file the body was written in, and its text. Needed to turn node spans into debug locations.
    public string SourceName { get; init; } = string.Empty;
    public string SourceText { get; init; } = string.Empty;

    public static readonly CompositeListener<BodyCompilation, AstNode> Listener =
        CompositeListener<BodyCompilation, AstNode>.Build()
            .With(new VariableDeclarationListener())
            .With(new CallExpressionListener(true))
            .With(new TypedMacroListener())
            .With(new BinaryOperatorListener())
            .With(new ContinueListener())
            .With(new BreakListener())
            .With(new DoWhileStatementListener())
            .With(new ThrowStatementListener())
            .With(new ReturnStatementListener())
            .With(new WhileStatementListener())
            .With(new IfStatementListener())
            .ToListener();

    // Compiles a body node. Its source location becomes the location of the instructions it emits, so every
    // statement gets a sequence point. Only done when debug symbols are requested, so release builds are unchanged.
    public static void ListenWithLocation(BodyCompilation context, AstNode node)
    {
        if (context.Driver.Settings.DebugSymbols && context.SourceText.Length > 0)
            context.Builder.SetNextDebugLocation(DebugLocations.For(node, context.SourceName, context.SourceText));

        Listener.Listen(context, node);
    }

    public object? Tag { get; set; }

    // True when the block already ends with a return, throw or branch, so no further branch may be added to it.
    public static bool IsTerminated(BasicBlock block)
    {
        return block.Last is ReturnInst or ThrowInst or BranchInst;
    }

    // Loops that are open at the current point, innermost last. break and continue act on the innermost loop.
    public Stack<LoopBranches> Loops { get; } = new();

    // Finds the loop a break or continue refers to: the innermost loop, or the innermost loop with the given label.
    public LoopBranches? FindLoop(string? label)
    {
        foreach (var loop in Loops)
        {
            if (label is null || loop.Label == label)
                return loop;
        }

        return null;
    }
}