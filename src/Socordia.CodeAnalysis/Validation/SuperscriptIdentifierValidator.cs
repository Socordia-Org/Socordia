using MrKWatkins.Ast;
using MrKWatkins.Ast.Processing;
using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Validation;

// A superscript belongs to a unit name (`unit m² of f64;`), where it is only a convenience for `m2`. Anywhere else it
// would make an ordinary name, so it is reported instead of being folded: a variable, a function or a type does not
// carry one.
public class SuperscriptIdentifierValidator : Validator<AstNode, Identifier>
{
    protected override IEnumerable<Message> ValidateNode(Identifier node)
    {
        if (!ContainsSuperscript(node.Name))
        {
            return [];
        }

        return
        [
            new Message(MessageLevel.Error,
                $"'{node.Name}': a superscript belongs to a unit name, not to an identifier")
        ];
    }

    public static bool ContainsSuperscript(string name) => name.Any(c => c is '\u00B2' or '\u00B3');
}