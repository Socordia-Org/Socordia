using MrKWatkins.Ast;
using MrKWatkins.Ast.Processing;
using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Validation;

// A declaration keeps its name in a property, not as an Identifier child (`let x²` has no Identifier to look at), so
// the superscript check needs both: this one covers the declared names.
public class SuperscriptNameValidator : Validator<AstNode, Declaration>
{
    protected override IEnumerable<Message> ValidateNode(Declaration node)
    {
        if (node.PropertyName is not { } name || !SuperscriptIdentifierValidator.ContainsSuperscript(name))
        {
            return [];
        }

        return
        [
            new Message(MessageLevel.Error,
                $"'{name}': a superscript belongs to a unit name, not to an identifier")
        ];
    }
}