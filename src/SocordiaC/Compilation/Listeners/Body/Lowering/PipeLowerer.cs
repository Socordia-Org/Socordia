using MrKWatkins.Ast.Processing;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Compilation.Listeners.Body.Lowering;

// `value |> f(args)` passes `value` as the first argument of `f`, so it is written as the call `f(value, args)` before
// validation. The left side is then checked against the first parameter by the ordinary call check, so a mismatch is
// reported as a call error. Nested pipes read left to right: `x |> f() |> g(y)` becomes `g(f(x), y)`.
public class PipeLowerer : Replacer<AstNode, BinaryOperatorExpression>
{
    protected override AstNode? ReplaceNode(BinaryOperatorExpression node)
    {
        if (node.Operator != "|>")
        {
            return node;
        }

        if (node.Right is not CallExpression call)
        {
            node.AddError("The right side of '|>' must be a function call");
            return node;
        }

        return Lower(node, call);
    }

    // The left side is lowered first when it is a pipe too, so the call receives a value, not another pipe.
    private static AstNode Lower(BinaryOperatorExpression node, CallExpression call)
    {
        var first = node.Left is BinaryOperatorExpression { Operator: "|>", Right: CallExpression innerCall } inner
            ? Lower(inner, innerCall)
            : AstCloner.Clone(node.Left);

        var arguments = new List<AstNode> { first };
        arguments.AddRange(call.Arguments.Select(argument => AstCloner.Clone(argument)));

        return new CallExpression(new Identifier(call.Callee.Name), arguments, call.TypeArguments);
    }
}
