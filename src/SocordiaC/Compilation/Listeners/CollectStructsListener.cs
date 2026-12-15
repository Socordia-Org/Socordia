using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectStructsListener : Listener<Driver, AstNode, StructDeclaration>
{
    protected override void ListenToNode(Driver context, StructDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var genericParameters = Utils.CreateGenericParameters(node.TypeParameters, node.GenericConstraints);
        var typeName = Utils.TypeDefinitionName(node.Name, genericParameters.Length);
        var type = context.Compilation.Module.CreateType(ns, typeName,
            Utils.GetTypeModifiers(node) | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            context.Compilation.Resolver.SysTypes.ValueType,
            genericParameters.Length == 0 ? null! : genericParameters);

        Mappings.Types[node] = type;

        Utils.EmitAnnotations(node, type);
    }
}