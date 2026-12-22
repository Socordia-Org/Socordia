using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Semantics.Binding;

namespace SocordiaC.Compilation.Listeners;

public class CollectClassesListener : Listener<Driver, AstNode, ClassDeclaration>
{
    protected override void ListenToNode(Driver context, ClassDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        Utils.RejectVariance(node, node.TypeParameterVariances);
        var genericParameters = Utils.CreateGenericParameters(node.TypeParameters, node.GenericConstraints);
        var typeName = TypeNameSyntax.DefinitionName(node.Name, genericParameters.Length);
        var type = context.Compilation.Module.CreateType(ns, typeName, Utils.GetTypeModifiers(node), null!,
            genericParameters.Length == 0 ? null! : genericParameters);

        Mappings.Types[node] = type;

        Utils.EmitAnnotationsLater(node, type);
        Utils.EmitTypeParameterDefaults(node, type, context.Compilation.Module);
    }
}