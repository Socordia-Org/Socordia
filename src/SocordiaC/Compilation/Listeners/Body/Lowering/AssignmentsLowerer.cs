using MrKWatkins.Ast.Processing;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Compilation.Listeners.Body.Lowering;

public class AssignmentsLowerer : Replacer<AstNode, BinaryOperatorExpression>
{
    private static readonly List<string> ShortAssignmentOperators =
    [
        "+=",
        "-=",
        "/=",
        "*="
    ];

    protected override AstNode? ReplaceNode(BinaryOperatorExpression node)
    {
        if (!ShortAssignmentOperators.Contains(node.Operator))
        {
            return node;
        }

        // `x.Name += value` and `name += value` are left for the body listener: the target may be an event, or a type
        // with its own compound operator, and only the listener knows the type of the target.
        if (node.Operator is "+=" or "-=" or "*=" or "/=" && node.Left is Identifier or BinaryOperatorExpression { Operator: "." or "::" })
        {
            return node;
        }

        // The target is read and written, so the rewrite needs two copies of it: a node has only one parent, and
        // reusing the same node in both places would leave it attached to the second one only.
        var newOperator = node.Operator.Replace("=", "");
        var target = AstCloner.Clone(node.Left);
        var right = AstCloner.Clone(node.Right);

        return new BinaryOperatorExpression("=", AstCloner.Clone(node.Left),
            new BinaryOperatorExpression(newOperator, target, right)
        );
    }
}