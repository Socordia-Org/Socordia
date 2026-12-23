using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using Socordia.Semantics.Binding;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectStructsListener : Listener<Driver, AstNode, StructDeclaration>
{
    protected override void ListenToNode(Driver context, StructDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        Utils.RejectVariance(node, node.TypeParameterVariances);
        var genericParameters = Utils.CreateGenericParameters(node.TypeParameters, node.GenericConstraints);
        var typeName = TypeNameSyntax.DefinitionName(node.Name, genericParameters.Length);
        var type = context.Compilation.Module.CreateType(ns, typeName,
            Utils.GetTypeModifiers(node) | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            context.Compilation.Resolver.SysTypes.ValueType,
            genericParameters.Length == 0 ? null! : genericParameters);

        if (!node.HasModifier(Modifier.Mutable))
        {
            type.AddIsReadOnlyAttribute(context.Compilation);
        }

        Mappings.Types[node] = type;

        // A struct that is an interpolated-string handler is remembered by its name, so a call can find it while the
        // arguments are compiled, before the attribute is read back from the emitted type.
        if (node.Annotations.Any(annotation => annotation.Is("InterpolatedStringHandler")))
        {
            Mappings.InterpolatedStringHandlers.Add(type);
        }

        Utils.EmitAnnotationsLater(node, type);
        Utils.EmitTypeParameterDefaults(node, type, context.Compilation.Module);
    }
}