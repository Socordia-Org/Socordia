using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace SocordiaC.Compilation.Listeners;

public class CollectRulesListener : Listener<Driver, AstNode, RulesDeclaration>
{
    protected override void ListenToNode(Driver context, RulesDeclaration node)
    {
        // `rules for m` parses the target as a SimpleTypeName, so accept both forms.
        if (node.Target is UnitTypeName unitTypeName)
        {
            GenerateUnitConversionRules(unitTypeName.Unit, node, context);
        }
        else if (node.Target is SimpleTypeName simpleTypeName)
        {
            GenerateUnitConversionRules(simpleTypeName, node, context);
        }

        base.ListenToNode(context, node);
    }

    private void GenerateUnitConversionRules(SimpleTypeName typename, RulesDeclaration node, Driver context)
    {
        var ns = context.GetNamespaceOf(node);
        var targetType = context.Compilation.Module.FindType(ns, ParsingUtils.ToPascalCase(typename.Name));

        if (targetType is null)
        {
            typename.AddError("Unit not found");
            return;
        }

        if (!targetType.IsUnitType())
        {
            typename.AddError("Type is not a unit type");
        }
    }
}