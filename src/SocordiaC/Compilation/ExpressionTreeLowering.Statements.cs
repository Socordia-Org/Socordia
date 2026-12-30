using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace SocordiaC.Compilation;

// The statements of a block lambda: Block, Loop, Throw and the jumps between labels.
public sealed partial class ExpressionTreeLowering
{
    private Value? returnLabel;
    private TypeDesc returnType = PrimType.Void;
    private List<(string? Name, Value Break, Value Continue)> loops = [];

    // The body of a block lambda ends in the label its `return` statements jump to.
    private TreeNode? BuildBody(Block block)
    {
        var isVoid = returnType.Kind == PrimType.Void.Kind;
        returnLabel = Keep(Factory("Label", "Type,String", TypeOfValue(returnType), ConstString.Create("return")),
            typeof(System.Linq.Expressions.LabelTarget));

        if (BuildBlock(block) is not { } statements)
        {
            return null;
        }

        var end = isVoid
            ? Factory("Label", "LabelTarget", returnLabel)
            : Factory("Label", "LabelTarget,Expression", returnLabel,
                Factory("Default", "Type", TypeOfValue(returnType)));
        return new TreeNode(Factory("Block", "Type,Expression[]", TypeOfValue(returnType),
            ExpressionArray([statements.Tree, end])), returnType);
    }

    // A void block of the given statements, declaring the variables that they use.
    private TreeNode Sequence(IReadOnlyList<Value> variables, IReadOnlyList<Value> statements)
    {
        IReadOnlyList<Value> body = statements.Count > 0 ? statements : [Factory("Empty", "")];
        return Void(Factory("Block", "Type,IEnumerable,Expression[]", TypeOfValue(PrimType.Void),
            NewArray(Import(typeof(System.Linq.Expressions.ParameterExpression)), variables), ExpressionArray(body)));
    }

    private TreeNode? BuildBlock(Block block)
    {
        var outer = names;
        names = new Dictionary<string, TreeNode>(outer, StringComparer.Ordinal);
        try
        {
            var variables = new List<Value>();
            var statements = new List<Value>();
            var failed = false;
            foreach (var statement in block.Children)
            {
                var built = statement is VariableStatement declaration
                    ? BuildVariable(declaration, variables)
                    : BuildStatement(statement);
                if (built is null)
                {
                    failed = true;
                    continue;
                }

                statements.Add(built.Tree);
            }

            return failed ? null : Sequence(variables, statements);
        }
        finally
        {
            names = outer;
        }
    }

    private TreeNode? BuildVariable(VariableStatement declaration, List<Value> variables)
    {
        TypeDesc? type = null;
        if (declaration.Type is { } written and not NoTypeName)
        {
            type = Utils.GetTypeFromNode(written, compilation.Method.Definition.DeclaringType, declaration,
                compilation.Method.GenericParams);
        }

        var value = Build(declaration.Initializer, type);
        if (value is null)
        {
            return null;
        }

        type ??= value.Type;
        value = Coerce(value, type, declaration);
        if (value is null)
        {
            return null;
        }

        var variable = Declare(declaration.Name, type);
        variables.Add(variable.Tree);
        return new TreeNode(Factory("Assign", "Expression,Expression", variable.Tree, value.Tree), type);
    }

    private TreeNode? BuildStatement(AstNode statement)
    {
        switch (statement)
        {
            case Block block:
                return BuildBlock(block);

            case ReturnStatement result:
                return BuildReturn(result);

            case IfStatement branch:
                var test = Build(branch.Condition);
                var then = BuildBlock(branch.Body);
                var otherwise = BuildBlock(branch.ElseBlock);
                return test is null || then is null || otherwise is null
                    ? null
                    : Void(Factory("IfThenElse", "Expression,Expression,Expression", test.Tree, then.Tree,
                        otherwise.Tree));

            case WhileStatement loop:
                return BuildWhile(loop);

            case DoWhileStatement loop:
                return BuildDoWhile(loop);

            case ForStatement { IsAwait: false } loop:
                return BuildFor(loop);

            case BreakStatement jump:
                return BuildJump("Break", jump.Label, jump, target => target.Break);

            case ContinueStatement jump:
                return BuildJump("Continue", jump.Label, jump, target => target.Continue);

            case ThrowStatement { Expression: EmptyNode }:
                return Void(Factory("Rethrow", ""));

            case ThrowStatement raised:
                return Build(raised.Expression) is { } exception
                    ? Void(Factory("Throw", "Expression", exception.Tree))
                    : null;

            default:
                return Build(statement);
        }
    }

    private TreeNode? BuildReturn(ReturnStatement result)
    {
        if (returnLabel is null)
        {
            return Unsupported(result);
        }

        if (returnType.Kind == PrimType.Void.Kind)
        {
            return Void(Factory("Return", "LabelTarget", returnLabel));
        }

        var value = Build(result.Value, returnType);
        value = value is null ? null : Coerce(value, returnType, result);
        return value is null ? null : Void(Factory("Return", "LabelTarget,Expression", returnLabel, value.Tree));
    }

    private TreeNode? BuildJump(string factory, string? label, AstNode jump,
        Func<(string? Name, Value Break, Value Continue), Value> target)
    {
        for (var index = loops.Count - 1; index >= 0; index--)
        {
            if (label is null || loops[index].Name == label)
            {
                return Void(Factory(factory, "LabelTarget", target(loops[index])));
            }
        }

        return Unsupported(jump);
    }

    private Value NewLabel(string name) =>
        Keep(Factory("Label", "String", ConstString.Create(name)), typeof(System.Linq.Expressions.LabelTarget));

    // Builds the body of a loop while its jump labels are the innermost ones.
    private TreeNode? LoopBody(Block body, string? label, Value breakLabel, Value continueLabel)
    {
        loops.Add((label, breakLabel, continueLabel));
        var built = BuildBlock(body);
        loops.RemoveAt(loops.Count - 1);
        return built;
    }

    private Value BreakUnless(Value test, Value breakLabel) => Factory("IfThen", "Expression,Expression",
        Factory("Not", "Expression", test), Factory("Break", "LabelTarget", breakLabel));

    private Value Binary(string factory, Value left, Value right) =>
        Factory(factory, "Expression,Expression", left, right);

    private TreeNode? BuildWhile(WhileStatement loop)
    {
        var breakLabel = NewLabel("break");
        var continueLabel = NewLabel("continue");
        var test = Build(loop.Condition);
        var body = LoopBody(loop.Body, loop.Label, breakLabel, continueLabel);
        if (test is null || body is null)
        {
            return null;
        }

        var step = Sequence([], [BreakUnless(test.Tree, breakLabel), body.Tree]);
        return Void(Factory("Loop", "Expression,LabelTarget,LabelTarget", step.Tree, breakLabel, continueLabel));
    }

    private TreeNode? BuildDoWhile(DoWhileStatement loop)
    {
        var breakLabel = NewLabel("break");
        var continueLabel = NewLabel("continue");
        var body = LoopBody(loop.Body, loop.Label, breakLabel, continueLabel);
        var test = Build(loop.Condition);
        if (test is null || body is null)
        {
            return null;
        }

        var step = Sequence([],
        [
            body.Tree, Factory("Label", "LabelTarget", continueLabel), BreakUnless(test.Tree, breakLabel)
        ]);
        return Void(Factory("Loop", "Expression,LabelTarget", step.Tree, breakLabel));
    }

    // `for x in a..b` counts towards the second bound. `for x in array` walks the items.
    private TreeNode? BuildFor(ForStatement loop)
    {
        if (loop.VarExpr is not Identifier variable)
        {
            return Unsupported(loop);
        }

        var outer = names;
        names = new Dictionary<string, TreeNode>(outer, StringComparer.Ordinal);
        try
        {
            return loop.Arr is BinaryOperatorExpression { Operator: ".." or "..<" } range
                ? BuildRangeFor(loop, variable.Name, range)
                : BuildItemsFor(loop, variable.Name);
        }
        finally
        {
            names = outer;
        }
    }

    private TreeNode? BuildRangeFor(ForStatement loop, string name, BinaryOperatorExpression range)
    {
        var from = Build(range.Left);
        var to = from is null ? null : Build(range.Right, from.Type);
        if (from is null || to is null)
        {
            return null;
        }

        if (!SameType(from.Type, to.Type)
            || (from.Type.Kind != PrimType.Int32.Kind && from.Type.Kind != PrimType.Int64.Kind))
        {
            loop.AddError("A for loop in an expression tree needs i32 or i64 bounds");
            return null;
        }

        var breakLabel = NewLabel("break");
        var continueLabel = NewLabel("continue");
        var end = Declare(Utils.GenerateIdentifier(), from.Type);
        var up = Declare(Utils.GenerateIdentifier(), PrimType.Bool);
        var counter = Declare(name, from.Type);
        var body = LoopBody(loop.Body, loop.Label, breakLabel, continueLabel);
        if (body is null)
        {
            return null;
        }

        var inclusive = range.Operator == "..";
        var test = Factory("Condition", "Expression,Expression,Expression", up.Tree,
            Binary(inclusive ? "LessThanOrEqual" : "LessThan", counter.Tree, end.Tree),
            Binary(inclusive ? "GreaterThanOrEqual" : "GreaterThan", counter.Tree, end.Tree));
        var next = Factory("Condition", "Expression,Expression,Expression", up.Tree,
            Factory("Increment", "Expression", counter.Tree), Factory("Decrement", "Expression", counter.Tree));
        var step = Sequence([],
        [
            BreakUnless(test, breakLabel),
            body.Tree,
            Factory("Label", "LabelTarget", continueLabel),
            Binary("Assign", counter.Tree, next)
        ]);

        return Sequence([end.Tree, up.Tree, counter.Tree],
        [
            Binary("Assign", counter.Tree, from.Tree),
            Binary("Assign", end.Tree, to.Tree),
            Binary("Assign", up.Tree, Binary("LessThanOrEqual", counter.Tree, end.Tree)),
            Factory("Loop", "Expression,LabelTarget", step.Tree, breakLabel)
        ]);
    }

    private TreeNode? BuildItemsFor(ForStatement loop, string name)
    {
        var source = Build(loop.Arr);
        if (source is null)
        {
            return null;
        }

        var items = Declare(Utils.GenerateIdentifier(), source.Type);
        var index = Declare(Utils.GenerateIdentifier(), PrimType.Int32);
        var length = Member(items, "Length", loop);
        var current = length is null ? null : ItemAt(items, index, loop);
        if (length is null || current is null)
        {
            return null;
        }

        var breakLabel = NewLabel("break");
        var continueLabel = NewLabel("continue");
        var item = Declare(name, current.Type);
        var body = LoopBody(loop.Body, loop.Label, breakLabel, continueLabel);
        if (body is null)
        {
            return null;
        }

        var step = Sequence([item.Tree],
        [
            BreakUnless(Binary("LessThan", index.Tree, length.Tree), breakLabel),
            Binary("Assign", item.Tree, current.Tree),
            body.Tree,
            Factory("Label", "LabelTarget", continueLabel),
            Binary("Assign", index.Tree, Factory("Increment", "Expression", index.Tree))
        ]);

        return Sequence([items.Tree, index.Tree],
        [
            Binary("Assign", items.Tree, source.Tree),
            Binary("Assign", index.Tree, Snapshot(ConstInt.CreateI(0)).Tree),
            Factory("Loop", "Expression,LabelTarget", step.Tree, breakLabel)
        ]);
    }
}
