using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Core.CompilerService;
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

        // A class declared inside another class is a nested type of it, so the CLR nests it under the outer type.
        var type = node.Parent is ClassDeclaration outer && Mappings.Types.TryGetValue(outer, out var outerType)
            ? outerType.CreateNestedType(typeName, Utils.GetTypeModifiers(node),
                genericParameters.Length == 0 ? null! : genericParameters, null!)
            : context.Compilation.Module.CreateType(ns, typeName, Utils.GetTypeModifiers(node), null!,
                genericParameters.Length == 0 ? null! : genericParameters);

        Mappings.Types[node] = type;
        Utils.RecordMarkedType(context, node, type);

        // A class generated from a string enum is marked, so a match over it can check that every member has an arm.
        if (node.IsStringEnum)
            type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<StringEnumAttribute>());

        Utils.EmitAttributesLater(context, node, type);
        Utils.EmitTypeParameterDefaults(node, type, context.Compilation.Module);

        // One mark per mixin the type includes, so a referencing compilation can match `*:mixin:Name`.
        foreach (var mixin in node.Includes)
            type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<MixinAppliedAttribute>(mixin.Name));
    }

    // The nested classes are collected by this listener too, so the walk goes into the children of a class.
    protected override bool ShouldListenToChildren(Driver context, ClassDeclaration node) => true;
}