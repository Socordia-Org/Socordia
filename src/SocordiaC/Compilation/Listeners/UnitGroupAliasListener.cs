using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using SocordiaC.Compilation.Scoping;

namespace SocordiaC.Compilation.Listeners;

// A unit group names a type that stands for its base unit, so `let m: mass` resolves to `kg`. This alias belongs to the
// document that declares the group; the base unit also carries the group name as an annotation, so the name is usable
// in a module that imports this one (see `Utils.FindUnitGroup`).
public class UnitGroupAliasListener : Listener<Driver, AstNode, UnitGroupDeclaration>
{
    protected override void ListenToNode(Driver context, UnitGroupDeclaration node)
    {
        var root = (Scope)node.Root.Tag!;

        root.TypeAliases.Add(node.Name, new SimpleTypeName(node.BaseUnit));
    }

    protected override bool ShouldListenToChildren(Driver context, UnitGroupDeclaration node) => false;
}
