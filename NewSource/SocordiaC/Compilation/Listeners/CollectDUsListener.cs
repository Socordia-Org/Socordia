using Cilica.AsmIO;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Declarations.DU;
using Socordia.Compilation;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectDUsListener : Listener<Driver, AstNode, DiscriminatedUnionDeclaration>
{
    protected override void ListenToNode(Driver context, DiscriminatedUnionDeclaration node)
    {
        // Emitted in the same shape as a .NET 11 union: a sealed struct marked with
        // System.Runtime.CompilerServices.UnionAttribute, holding one value per case.
        var ns = context.GetNamespaceOf(node);
        var unionType =
            context.Compilation.Module.CreateType(ns, node.Name,
                Utils.GetTypeModifiers(node) | TypeAttributes.Sealed | TypeAttributes.SequentialLayout);
        unionType.SetBaseType(context.KnownTypes.ValueType);
        unionType.AddCompilerGeneratedAttribute(context.Compilation);
        unionType.AddUnionAttribute(context.Compilation);

        foreach (var child in node.Children.OfType<DiscriminatedType>())
        {
            var caseType = unionType.CreateNestedType(child.Name,
                Utils.GetTypeModifiers(node), baseType: context.KnownTypes.ValueType);
            caseType.AddCompilerGeneratedAttribute(context.Compilation);

            foreach (var parameter in child.Children.OfType<ParameterDeclaration>())
            {
                caseType.CreateField(parameter.Name, new TypeSig(Utils.GetTypeFromNode(parameter.Type, unionType)),
                    Utils.GetFieldModifiers(parameter));
            }

            var ctor = CommonIR.GenerateCtor(caseType);
            ctor.AddCompilerGeneratedAttribute(context.Compilation);
        }

        Utils.EmitAnnotations(node, unionType);
    }

    protected override bool ShouldListenToChildren(Driver context, DiscriminatedUnionDeclaration node)
    {
        return false;
    }
}