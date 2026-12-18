using Cilica.AsmIO;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectInterfacesListener : Listener<Driver, AstNode, InterfaceDeclaration>
{
    protected override void ListenToNode(Driver context, InterfaceDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var genericParameters = Utils.CreateGenericParameters(node.TypeParameters, node.GenericConstraints);
        var typeName = Utils.TypeDefinitionName(node.Name, genericParameters.Length);

        // An interface has no base type and no `BeforeFieldInit`: both make the emitted type unloadable, so the
        // flags of a class are reduced to the ones an interface may carry.
        var type = context.Compilation.Module.CreateType(ns, typeName,
            Utils.GetTypeModifiers(node) & ~TypeAttributes.BeforeFieldInit
            | TypeAttributes.Interface | TypeAttributes.Abstract,
            null!, genericParameters.Length == 0 ? null! : genericParameters);

        // An interface must not name a base type. Creating a type fills in Object, so the base type is cleared.
        type.SetBaseType(null!);
        Mappings.Types[node] = type;

        Utils.EmitAnnotationsLater(node, type);
        Utils.EmitTypeParameterDefaults(node, type, context.Compilation.Module);
        EmitMembers(node, type, context.Compilation);
    }

    // A member of an interface is a signature without a body: it is public, virtual and abstract, so a type that
    // implements the interface supplies the method the runtime maps it to.
    private static void EmitMembers(InterfaceDeclaration node, TypeDef type, Cilica.Compilation compilation)
    {
        foreach (var member in node.Children.OfType<FunctionDefinition>())
        {
            // The receiver is declared like the one of a member of a class, so both signatures end up the same.
            var parameters = new List<ParamDef> { new(new TypeSig(Utils.SelfType(type)), "self") };
            var genericParams = Utils.CreateGenericParameters(member.Signature.TypeParameters,
                member.Signature.GenericConstraints, isMethodParam: true);

            foreach (var param in member.Signature.Parameters)
            {
                var paramType = Utils.GetTypeFromNode(param.Type, type, param.Type, genericParams);
                var paramAttribs = ParameterAttributes.None;

                if (param.IsOut)
                {
                    paramType = paramType.CreateByref();
                    paramAttribs |= ParameterAttributes.Out;
                }

                var paramDef = new ParamDef(new TypeSig(paramType), param.Name, paramAttribs);

                if (param.IsParams)
                {
                    paramDef.AddParamArrayAttribute(compilation);
                }

                parameters.Add(paramDef);
            }

            var returnType = Utils.GetTypeFromNode(member.Signature.ReturnType, type,
                member.Signature.ReturnType, genericParams);
            var attributes = MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Abstract
                             | MethodAttributes.HideBySig | MethodAttributes.NewSlot;

            var method = type.CreateMethod(member.Signature.Name.Name, returnType, [.. parameters], attributes,
                genericParams.Length == 0 ? null! : genericParams);

            if (genericParams.Length > 0)
            {
                Utils.ApplyMethodGenericConstraints(member, type, method.GenericParams);
            }
        }
    }
}