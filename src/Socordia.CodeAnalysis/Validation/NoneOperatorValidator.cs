using MrKWatkins.Ast;
using MrKWatkins.Ast.Processing;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Validation;

// A `none` operator takes no operands and returns the type its implement block extends, so a bare `none` yields a
// value of that type.
public class NoneOperatorValidator : Validator<AstNode, FunctionDefinition>
{
    protected override IEnumerable<Message> ValidateNode(FunctionDefinition node)
    {
        if (node.Signature.Name.Name != "none" || !node.Modifiers.Contains(Modifier.Operator)
            || node.Parent is not ImplementationDeclaration implementation)
        {
            return [];
        }

        var messages = new List<Message>();

        if (node.Signature.Parameters.Any())
        {
            messages.Add(new Message(MessageLevel.Error, "The 'none' operator takes no operands"));
        }

        var returnType = node.Signature.ReturnType?.ToString();
        var target = implementation.Target.ToString();

        if (returnType is null || returnType != target)
        {
            messages.Add(new Message(MessageLevel.Error,
                $"The 'none' operator must return '{target}', the type of its implement block"));
        }

        return messages;
    }
}
