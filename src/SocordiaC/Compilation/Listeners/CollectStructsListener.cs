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
        var attributes = Utils.GetTypeModifiers(node) | TypeAttributes.Sealed | TypeAttributes.SequentialLayout;
        var baseType = context.Compilation.Resolver.SysTypes.ValueType;
        var parameters = genericParameters.Length == 0 ? null! : genericParameters;

        // A struct declared inside a class or struct is a nested type of it, as a nested class is.
        var type = node.Parent is ClassDeclaration outer && Mappings.Types.TryGetValue(outer, out var outerType)
            ? outerType.CreateNestedType(typeName, attributes, parameters, baseType)
            : context.Compilation.Module.CreateType(ns, typeName, attributes, baseType, parameters);

        if (!node.HasModifier(Modifier.Mutable))
        {
            type.AddIsReadOnlyAttribute(context.Compilation);
        }

        Mappings.Types[node] = type;
        Utils.RecordMarkedType(context, node, type);

        // A struct that is an interpolated-string handler is remembered by its name, so a call can find it while the
        // arguments are compiled, before the attribute is read back from the emitted type.
        if (node.Attributes.Any(attribute => attribute.Is("InterpolatedStringHandler")))
        {
            Mappings.InterpolatedStringHandlers.Add(type);
        }

        Utils.EmitAttributesLater(context, node, type);
        Utils.EmitTypeParameterDefaults(node, type, context.Compilation.Module);
    }
}