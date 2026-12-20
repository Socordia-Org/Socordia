using MrKWatkins.Ast.Processing;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Compilation.Listeners.Body.Lowering;

// `value |> f(args)` passes `value` as the first argument of `f`, so it is written as the call `f(value, args)` before
// validation. The left side is then checked against the first parameter by the ordinary call check, so a mismatch is
// reported as a call error. Nested pipes read left to right: `x |> f() |> g(y)` becomes `g(f(x), y)`.
// A member or static call works the same way: `x |> receiver.Method(y)` becomes `receiver.Method(x, y)`.
public class PipeLowerer : Replacer<AstNode, BinaryOperatorExpression>
{
    protected override AstNode? ReplaceNode(BinaryOperatorExpression node)
    {
        if (node.Operator != "|>")
        {
            return node;
        }

        if (!IsCall(node.Right))
        {
            node.AddError("The right side of '|>' must be a function call");
            return node;
        }

        return Lower(node);
    }

    // The left side is lowered first when it is a pipe too, so the call receives a value, not another pipe.
    private static AstNode Lower(BinaryOperatorExpression node)
    {
        var first = node.Left is BinaryOperatorExpression { Operator: "|>" } inner && IsCall(inner.Right)
            ? Lower(inner)
            : AstCloner.Clone(node.Left);

        return InsertFirstArgument(node.Right, first);
    }

    // A call is either a free function `f(...)` or a member call `receiver.M(...)` / `Type::M(...)`.
    private static bool IsCall(AstNode node) => node switch
    {
        CallExpression => true,
        BinaryOperatorExpression { Operator: "." or "::", Right: CallExpression } => true,
        _ => false
    };

    private static AstNode InsertFirstArgument(AstNode right, AstNode first)
    {
        return right switch
        {
            CallExpression call => BuildCall(call, first),
            BinaryOperatorExpression { Operator: "." or "::", Right: CallExpression call } access =>
                new BinaryOperatorExpression(access.Operator, AstCloner.Clone(access.Left), BuildCall(call, first)),
            _ => throw new InvalidOperationException("The right side of '|>' was checked to be a call.")
        };
    }

    private static CallExpression BuildCall(CallExpression call, AstNode first)
    {
        var arguments = new List<AstNode> { first };
        arguments.AddRange(call.Arguments.Select(argument => AstCloner.Clone(argument)));

        return new CallExpression(new Identifier(call.Callee.Name), arguments, call.TypeArguments);
    }
}
