using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Iterators;
using SocordiaC.Compilation.Scoping;

namespace SocordiaC.Compilation.Listeners.Body;

public record BodyCompilation(Driver Driver, MethodDef Method, IRBuilder Builder, Scope Scope)
{
    // The file the body was written in, and its text. Needed to turn node spans into debug locations.
    public string SourceName { get; init; } = string.Empty;
    public string SourceText { get; init; } = string.Empty;

    // An expression-bodied function returns its single expression. For a `none` return type that expression is evaluated
    // for its effect, as in a statement, rather than being rejected as a returned value.
    public bool IsExpressionBody { get; init; }

    // The names a lambda of this function reads. A `let` with one of these names is stored in a shared box, so the
    // lambda and the function see the same variable.
    public IReadOnlySet<string> CapturedNames { get; init; } = new HashSet<string>();

    // The scope that holds the parameters and fields of the function. Scope cleanup on a return or throw stops before
    // it, so those values are never destroyed as if they were locals of a block.
    public Scope? RootScope { get; init; }

    // Set when compiling an iterator body into the MoveNext method of its state machine.
    public IteratorContext? Iterator { get; init; }

    // The original type that supplies the members an implicit receiver reaches. For an iterator this is the declaring
    // type of the iterator method rather than the generated state machine.
    public TypeDefOrSpec? MemberOwner { get; init; }

    // The declared member whose body is being compiled. For an iterator this is the iterator function rather than the
    // generated state-machine method.
    public FunctionDefinition? MemberNode { get; init; }

    public TypeDefOrSpec ContainingType => MemberOwner ?? Method.Definition.DeclaringType;

    // Whether `self` and an implicit receiver exist in the body, and the receiver value to use. For an iterator these
    // point at the captured receiver instead of MoveNext's state-machine `this`.
    public bool? HasReceiver { get; init; }
    public Value? ReceiverOverride { get; init; }

    // True while compiling the condition of an `if`. A pattern binding in an `is` expression is declared in the scope of
    // the condition and is visible in the true branch, so it is only allowed there.
    public bool AllowPatternBindings { get; init; }

    public bool CanUseSelf => HasReceiver ?? !Method.IsStatic;
    public Value SelfValue => ReceiverOverride ?? Method.Body!.Args[0];

    public static readonly CompositeListener<BodyCompilation, AstNode> Listener =
        CompositeListener<BodyCompilation, AstNode>.Build()
            .With(new VariableDeclarationListener())
            .With(new DeconstructionListener())
            .With(new BlockStatementListener())
            .With(new CallExpressionListener(true))
            .With(new AwaitExpressionListener())
            .With(new TypedMacroListener())
            .With(new BinaryOperatorListener())
            .With(new ContinueListener())
            .With(new BreakListener())
            .With(new DoWhileStatementListener())
            .With(new TryStatementListener())
            .With(new ThrowStatementListener())
            .With(new RaiseStatementListener())
            .With(new ReturnStatementListener())
            .With(new IlStatementListener())
            .With(new YieldStatementListener())
            .With(new WhileStatementListener())
            .With(new FixedStatementListener())
            .With(new ForStatementListener())
            .With(new IfStatementListener())
            .With(new MatchStatementListener())
            .With(new MatchExpressionListener())
            .ToListener();

    // Compiles a body node. Its source location becomes the location of the instructions it emits, so every
    // statement gets a sequence point. Only done when debug symbols are requested, so release builds are unchanged.
    public static void ListenWithLocation(BodyCompilation context, AstNode node, bool evenWhenTerminated = false)
    {
        // A statement behind the terminator of its block never runs: a constant condition kept a branch that returns,
        // or an if with a returning else ended the block. Emitting it would put instructions behind the terminator,
        // which the IR rejects, so it is dropped the way the untaken branch of a constant condition is.
        if (!evenWhenTerminated && context.Builder.Block is { } block && IsTerminated(block))
            return;

        if (context.Driver.Settings.DebugSymbols && context.SourceText.Length > 0)
            context.Builder.SetNextDebugLocation(DebugLocations.For(node, context.SourceName, context.SourceText));

        Listener.Listen(context, node);
    }

    // The block a try statement runs on the way out. Its code has to run even when the block already ended, so it is
    // never dropped; the ordering of a return and a finally block is not implemented, and the IR check reports it
    // instead of the code disappearing.
    public static bool RunsOnTheWayOut(AstNode node) =>
        node is Block
        && node.HasParent
        && node.Parent is TryStatement { Children.Count: > 1 } tryStatement
        && ReferenceEquals(tryStatement.Children[1], node);

    public object? Tag { get; set; }

    // True when the block already ends with a return, throw or branch, so no further branch may be added to it.
    public static bool IsTerminated(BasicBlock block)
    {
        return block.Last is ReturnInst or ThrowInst or BranchInst or LeaveInst or ResumeInst;
    }

    // The try statements that are open at the current point; a return, and the exits of a finally block, depend on them.
    public TryState Try { get; } = new();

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