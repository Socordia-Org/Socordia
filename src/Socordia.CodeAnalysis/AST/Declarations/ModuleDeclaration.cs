using Socordia.CodeAnalysis.AST.Expressions;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class ModuleDeclaration : Declaration
{
    public ModuleDeclaration(AstNode name)
    {
        Children.Add(name);
    }

    public AstNode Name => Children[0];

    public string? Canonicalize() => Canonicalize(Name);

    public static string? Canonicalize(AstNode node)
    {
        var names = GetNames(node);

        if (!names.Any())
        {
            return null;
        }

        return string.Join('.', names);
    }

    // A dotted name nests on either side depending on its length (a.b.c), so both sides are flattened.
    private static IEnumerable<string> GetNames(AstNode node)
    {
        if (node is Identifier id)
        {
            return [id.Name];
        }

        if (node is BinaryOperatorExpression { Operator: "." } bin)
        {
            return [.. GetNames(bin.Left), .. GetNames(bin.Right)];
        }

        return [];
    }
}