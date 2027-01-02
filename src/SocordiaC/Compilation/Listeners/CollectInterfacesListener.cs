using Cilica.AsmIO;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using Socordia.Semantics.Binding;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectInterfacesListener : Listener<Driver, AstNode, InterfaceDeclaration>
{
    protected override void ListenToNode(Driver context, InterfaceDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var genericParameters = Utils.CreateGenericParameters(node.TypeParameters, node.GenericConstraints,
            variances: node.TypeParameterVariances);
        var typeName = TypeNameSyntax.DefinitionName(node.Name, genericParameters.Length);

        // An interface has no base type and no `BeforeFieldInit`: both make the emitted type unloadable, so the
        // flags of a class are reduced to the ones an interface may carry.
        var type = context.Compilation.Module.CreateType(ns, typeName,
            Utils.GetTypeModifiers(node) & ~TypeAttributes.BeforeFieldInit
            | TypeAttributes.Interface | TypeAttributes.Abstract,
            null!, genericParameters.Length == 0 ? null! : genericParameters);

        // An interface must not name a base type. Creating a type fills in Object, so the base type is cleared.
        type.SetBaseType(null!);
        Mappings.Types[node] = type;

        Utils.EmitAttributesLater(context, node, type);
        Utils.EmitTypeParameterDefaults(node, type, context.Compilation.Module);
    }

    // A member of an interface is a signature without a body: it is public, virtual and abstract, so a type that
    // implements the interface supplies the method the runtime maps it to.
    // CollectTypesStage calls this once every type exists, so a signature may name a type declared further down.
    public static void EmitMembers(InterfaceDeclaration node, TypeDef type, Cilica.Compilation compilation)
    {
        EmitProperties(node, type);

        foreach (var member in node.Children.OfType<FunctionDefinition>())
        {
            var isStatic = member.HasModifier(Modifier.Static);

            if (isStatic)
            {
                if (!member.HasModifier(Modifier.Abstract))
                {
                    member.AddError("A static interface member must be declared 'abstract'");
                }

                if (member.Body is not null)
                {
                    member.AddError("A static abstract interface member cannot have a body");
                }
            }

            // A static member has no receiver. An instance member declares the receiver like a member of a class, so
            // both signatures end up the same.
            var parameters = new List<ParamDef>();
            if (!isStatic)
            {
                parameters.Add(new(new TypeSig(Utils.SelfType(type)), "self"));
            }

            var genericParams = Utils.CreateGenericParameters(member.Signature.TypeParameters,
                member.Signature.GenericConstraints, isMethodParam: true);
            Utils.RejectVariance(member, member.Signature.TypeParameterVariances);

            foreach (var param in member.Signature.Parameters)
            {
                var paramType = Utils.GetTypeFromNode(param.Type, type, param.Type, genericParams);
                var paramAttribs = ParameterAttributes.None;

                if (param.IsOut)
                {
                    paramType = paramType.CreateByref();
                    paramAttribs |= ParameterAttributes.Out;
                }

                if (Utils.VarianceViolation(type, paramType, output: false) is { } parameterViolation)
                {
                    member.AddError(parameterViolation);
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
            if (Utils.VarianceViolation(type, returnType, output: true) is { } returnViolation)
            {
                member.AddError(returnViolation);
            }

            // A static abstract interface member has no receiver and no virtual slot to declare, unlike an instance
            // member. The runtime still dispatches it through the constrained type parameter at a call site.
            var attributes = isStatic
                ? MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.Virtual
                  | MethodAttributes.Abstract | MethodAttributes.HideBySig
                : MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Abstract
                  | MethodAttributes.HideBySig | MethodAttributes.NewSlot;

            var method = type.CreateMethod(member.Signature.Name.Name, returnType, [.. parameters], attributes,
                genericParams.Length == 0 ? null! : genericParams);

            if (genericParams.Length > 0)
            {
                Utils.ApplyMethodGenericConstraints(member, type, method.GenericParams);
            }
        }
    }

    // A property of an interface is a pair of abstract accessors and the metadata entry that names them.
    private static void EmitProperties(InterfaceDeclaration node, TypeDef type)
    {
        const MethodAttributes attributes = MethodAttributes.Public | MethodAttributes.Virtual
                                            | MethodAttributes.Abstract | MethodAttributes.HideBySig
                                            | MethodAttributes.NewSlot | MethodAttributes.SpecialName;

        foreach (var property in node.Children.OfType<PropertyDeclaration>())
        {
            if (property.HasModifier(Modifier.Static))
            {
                property.AddError("Static interface properties are not supported");
                continue;
            }

            if (property.Getter?.Body is not null || property.Setter?.Body is not null)
            {
                property.AddError("An interface property accessor cannot have a body");
            }

            var propertyType = Utils.GetTypeFromNode(property.Type!, type);
            var self = new ParamDef(new TypeSig(Utils.SelfType(type)), "self");

            var getter = property.Getter is null
                ? null
                : type.CreateMethod("get_" + property.Name, propertyType, [self], attributes);
            var setter = property.Setter is null
                ? null
                : type.CreateMethod("set_" + property.Name, PrimType.Void,
                    [new ParamDef(new TypeSig(Utils.SelfType(type)), "self"),
                        new ParamDef(new TypeSig(propertyType), "value")], attributes);

            type.CreateProperty(property.Name, new MethodSig(new TypeSig(propertyType), [], true, 0), getter!, setter!,
                [], null!, System.Reflection.PropertyAttributes.None);
        }
    }
}
