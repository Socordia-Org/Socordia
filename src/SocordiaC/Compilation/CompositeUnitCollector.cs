using MrKWatkins.Ast;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace SocordiaC.Compilation;

// Composite units such as Km_Per_H have no declaration. For each composite name this creates a UnitDeclaration
// with f64 as the raw type, attached next to the first node that uses it, so it resolves in the same namespace.
public static class CompositeUnitCollector
{
    private const string RawType = "f64";

    public static List<(AstNode Parent, UnitDeclaration Unit)> Collect(IEnumerable<AstNode> roots)
    {
        var names = new HashSet<string>();
        var result = new List<(AstNode, UnitDeclaration)>();

        foreach (var root in roots)
        {
            foreach (var node in root.ThisAndDescendents)
            {
                var name = node switch
                {
                    UnitLiteral literal => literal.Unit,
                    UnitTypeName unitType => unitType.Unit.Name,
                    _ => null,
                };

                if (name is not null && IsComposite(name) && names.Add(name))
                {
                    // Declarations only belong at the top level, so attach to the root's declaration list
                    // (the tree's RootBlock), never inside a function body.
                    result.Add((root, new UnitDeclaration(name, new SimpleTypeName(RawType))));
                }
            }
        }

        return result;
    }

    private static bool IsComposite(string name) => name.Contains("_Per_") || name.Contains("_Times_");
}
