using Cilica.AsmIO;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Listeners;

public class CollectFunctionsListener : Listener<Driver, AstNode, FunctionDefinition>
{
    private TypeDesc GetReturnType(FunctionDefinition node, TypeDef type)
    {
        return Utils.GetTypeFromNode(node.Signature.ReturnType, type);
    }

    protected override void ListenToNode(Driver context, FunctionDefinition node)
    {
        // A member of an interface is a signature only, and CollectInterfacesListener declares it on the interface
        // itself. Without this it would become a static method of the globals type, with no body to compile.
        if (node.Parent is InterfaceDeclaration)
        {
            return;
        }

        var attrs = GetModifiers(node);
        var type = context.GetGlobalsType(context.GetNamespaceOf(node));
        var parameters = GetParameters(node, type, context);

        var name = node.Signature.Name.Name;

        // An operator is declared by a readable name but emitted under its CIL name, so the lookup finds it.
        if (node.HasModifier(Modifier.Operator) && OperatorNames.TryGetCilName(name, out var cilName))
        {
            name = cilName;
            attrs |= MethodAttributes.SpecialName;
        }

        var returnType = GetReturnType(node, type);
        var method = type.CreateMethod(name,
            returnType, [.. parameters], attrs);

        if (!node.Modifiers.Contains(Modifier.Extern))
        {
            method.Body = new MethodBody(method);
        }

        if (type.Name == "Functions" && method is { IsStatic: true, Name: "main" })
        {
            context.Compilation.Module.EntryPoint = method;
        }

        Mappings.Functions.Add(node, method);

        Utils.EmitAnnotations(node, method);
    }

    private IEnumerable<ParamDef> GetParameters(FunctionDefinition node, TypeDef type, Driver context)
    {
        var result = new List<ParamDef>();

        foreach (var param in node.Signature.Parameters)
        {
            var attribs = GetParameterAttributes(param);
            var paramType = Utils.GetTypeFromNode(param.Type, type);

            if (param.IsOut)
            {
                paramType = paramType.CreateByref();
            }

            var paramDef = new ParamDef(new TypeSig(paramType), param.Name, attribs)
            {
                DefaultValue = Utils.GetLiteralValue(param.DefaultValue)
            };

            if (param.IsParams)
            {
                paramDef.AddParamArrayAttribute(context.Compilation);
            }

            result.Add(paramDef);
        }

        return result;
    }

    private ParameterAttributes GetParameterAttributes(ParameterDeclaration node)
    {
        ParameterAttributes result = 0;

        if (node.DefaultValue != null)
        {
            result |= ParameterAttributes.HasDefault | ParameterAttributes.Optional;
        }

        if (node.IsOut)
        {
            result |= ParameterAttributes.Out;
        }

        return result;
    }

    private MethodAttributes GetModifiers(Declaration node)
    {
        var attrs = (MethodAttributes)0;

        if (node.Parent is RootBlock)
        {
            attrs |= MethodAttributes.Static;
        }

        foreach (var modifier in node.Modifiers)
        {
            attrs |= modifier switch
            {
                Modifier.Static => MethodAttributes.Static,
                Modifier.Private => MethodAttributes.Private,
                Modifier.Protected => MethodAttributes.Family,
                Modifier.Internal => MethodAttributes.Assembly,
                Modifier.Public => MethodAttributes.Public,
                Modifier.Operator => MethodAttributes.Public | MethodAttributes.Static,
                _ => throw new NotImplementedException()
            };
        }

        if (attrs == MethodAttributes.Static)
        {
            attrs |= MethodAttributes.Public;
        }

        return attrs;
    }

    protected override bool ShouldListenToChildren(Driver context, FunctionDefinition node)
    {
        return false;
    }
}