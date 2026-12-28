using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Core.CompilerService;

namespace SocordiaC.Compilation.Listeners;

public class CollectUnitsListener : Listener<Driver, AstNode, UnitDeclaration>
{
    protected override void ListenToNode(Driver context, UnitDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);

        // A declared unit and a unit the prefix build synthesized are the same kind of type.
        var type = UnitTypeFactory.Create(context, ns, ParsingUtils.ToPascalCase(node.Name), node.Name, node.Type);

        // A unit of a `prefixed` group accepts a prefix in front of its name. The attribute travels into the assembly,
        // so a program that references the library resolves its own `kW` from this `W`.
        if (context.PrefixedUnits.IsMember(node.Name))
        {
            type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<PrefixedAttribute>());
        }

        // The base unit of a group carries the group name, so `let m: mass` works in any module that imports this one.
        foreach (var (groupName, _) in context.UnitGroups.Where(declared => declared.BaseUnit == node.Name))
        {
            type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<UnitGroupAttribute>(groupName));
        }

        Utils.EmitAttributesLater(context, node, type);
    }
}
