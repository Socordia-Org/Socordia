using Cilica.AsmIO;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Operators;
using Socordia.Compilation;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Listeners;

public class CollectFunctionsListener : Listener<Driver, AstNode, FunctionDefinition>
{
    private TypeDesc GetReturnType(FunctionDefinition node, TypeDef type,
        IReadOnlyList<GenericParamType> methodParams)
    {
        return Utils.GetTypeFromNode(node.Signature.ReturnType, type, node.Signature.ReturnType, methodParams);
    }

    protected override void ListenToNode(Driver context, FunctionDefinition node)
    {
        // A member of an interface is a signature only, a member in a class/struct body belongs to that type, and a
        // member of an `implement` block is declared by CollectImplementationsListener. Without this they would become
        // static methods of the globals type.
        if (node.Parent is ClassDeclaration or PropertyDeclaration or IndexerDeclaration or ImplementationDeclaration)
        {
            return;
        }

        var attrs = GetModifiers(node);
        Utils.RejectVariance(node, node.Signature.TypeParameterVariances);
        var type = context.GetGlobalsType(context.GetNamespaceOf(node));
        var genericParams = Utils.CreateGenericParameters(node.Signature.TypeParameters,
            node.Signature.GenericConstraints, isMethodParam: true);
        var parameters = GetParameters(node, type, context, genericParams);

        var name = node.Signature.Name.Name;

        // An operator is declared by a readable name but emitted under its CIL name, so the lookup finds it.
        if (node.HasModifier(Modifier.Operator) && OperatorNames.TryGetCilName(name, out var cilName))
        {
            name = cilName;
            attrs |= MethodAttributes.SpecialName;
        }

        var returnType = GetReturnType(node, type, genericParams);
        var method = type.CreateMethod(name,
            returnType, [.. parameters], attrs, genericParams.Length == 0 ? null! : genericParams);

        if (genericParams.Length > 0)
        {
            Utils.ApplyMethodGenericConstraints(node, type, method.GenericParams);
            Utils.EmitTypeParameterDefaults(node.Signature.TypeParameters, node.Signature.TypeParameterDefaults,
                method, context.Compilation.Module);
        }

        // As in C#, an `extern` function has no body: its implementation lies outside the module. Any other function needs
        // a body, and a body on an `extern` function is an error.
        var isExtern = node.Modifiers.Contains(Modifier.Extern);
        if (isExtern && node.Body is not null)
        {
            node.AddError("An extern function cannot have a body.");
        }
        else if (!isExtern && node.Body is null)
        {
            node.AddError("Function body is missing");
        }

        if (!isExtern)
        {
            method.Body = new MethodBody(method);
        }

        if (node.Parent is RootBlock && method is { IsStatic: true, Name: "main" })
        {
            context.Compilation.Module.EntryPoint = method;
        }

        Mappings.Functions.Add(node, method);

        // As in C#, a return value of a named tuple type carries its element names in TupleElementNamesAttribute, so a
        // caller in another assembly reads the names back.
        if (node.Signature.ReturnType is TupleTypeName { ElementNames.Count: > 0 } tuple && method.ReturnParam is not null)
        {
            // The names are one array argument, so they are passed as a single value, not spread over the constructor.
            var names = tuple.ElementNames.Select(name => name ?? "").ToArray();
            var ctor = context.Compilation.Module.Resolver.Import(
                typeof(System.Runtime.CompilerServices.TupleElementNamesAttribute)).FindMethod(".ctor")!;
            method.ReturnParam.GetCustomAttribs(false).Add(new CustomAttrib(ctor, [names]));
        }

        // `@StringSyntax` on the function marks its string return value, as C# does for a return.
        var returnSyntax = ReturnStringSyntaxOf(node);
        if (returnSyntax is not null && method.ReturnParam is not null)
        {
            method.ReturnParam.AddStringSyntaxAttribute(returnSyntax, context.Compilation);
        }

        Utils.EmitAttributes(context, node, method, isModuleInitializerTarget: true);

        if (node.Attributes.Any(Utils.IsModuleInitializer))
        {
            RegisterModuleInitializer(context, node, method);
        }
    }

    // `@ModuleInitializer` marks a function that the module's initializer calls before any other code of the module
    // runs. The runtime runs such a call sequence through the type initializer of `<Module>`, so the function only has
    // to be callable with no arguments and no result - the shape C# requires of its module initializers.
    private static void RegisterModuleInitializer(Driver context, FunctionDefinition node, MethodDef method)
    {
        var valid = true;

        if (node.Parent is not RootBlock)
        {
            node.AddError("A module initializer must be a free function; a member of a type runs on an instance.");
            valid = false;
        }

        if (node.Signature.Parameters.Any())
        {
            node.AddError("A module initializer takes no parameters.");
            valid = false;
        }

        if (node.Signature.ReturnType is not SimpleTypeName { Name: "none" })
        {
            node.AddError("A module initializer returns nothing; declare it with `: none` or without a return type.");
            valid = false;
        }

        if (node.Modifiers.Contains(Modifier.Extern))
        {
            node.AddError("A module initializer needs a body.");
            valid = false;
        }

        if (!valid)
        {
            return;
        }

        method.AddModuleInitializerAttribute(context.Compilation);
        context.ModuleInitializers.Add(method);
    }

    private IEnumerable<ParamDef> GetParameters(FunctionDefinition node, TypeDef type, Driver context,
        IReadOnlyList<GenericParamType> methodParams)
    {
        var result = new List<ParamDef>();

        foreach (var param in node.Signature.Parameters)
        {
            var attribs = GetParameterAttributes(param);
            var paramType = Utils.GetTypeFromNode(param.Type, type, param.Type, methodParams);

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

            if (param.Type is TupleTypeName { ElementNames.Count: > 0 } tupleType)
            {
                paramDef.AddTupleElementNamesAttribute(tupleType.ElementNames, context.Compilation);
            }

            ValidateCallerArgumentMarker(node, param, "CallerArgumentExpression");
            ValidateCallerArgumentMarker(node, param, "CallerArgumentName");

            if (CallerArgumentNameOf(param, "CallerArgumentExpression") is { } expressionOf)
            {
                paramDef.AddCallerArgumentExpressionAttribute(expressionOf, context.Compilation);
            }

            if (CallerArgumentNameOf(param, "CallerArgumentName") is { } nameOf)
            {
                paramDef.AddCallerArgumentNameAttribute(nameOf, context.KnownAttributes);
            }

            if (param.Attributes.Any(attribute => attribute.Is("EnumeratorCancellation")))
            {
                paramDef.AddEnumeratorCancellationAttribute(context.Compilation);
            }

            if (param.Attributes.Any(attribute => attribute.Is("ConstantExpected")))
            {
                paramDef.AddConstantExpectedAttribute(context.Compilation);
            }

            ValidateStringSyntaxMarker(node, param);
            if (StringSyntaxOf(param) is { } syntax && Socordia.Compilation.Extensions.KnownStringSyntaxes.Contains(syntax))
            {
                paramDef.AddStringSyntaxAttribute(syntax, context.Compilation);
            }

            result.Add(paramDef);
        }

        return result;
    }

    // The syntax of a `@StringSyntax("name")` on the function, for a function returning `string`. Any other return type
    // is an error on the function, and an unknown name is an error as well.
    private static string? ReturnStringSyntaxOf(FunctionDefinition function)
    {
        var attribute = function.Attributes.FirstOrDefault(attribute => attribute.Is("StringSyntax"));
        if (attribute is null)
        {
            return null;
        }

        var syntax = attribute is { Children.Count: 1 } && attribute.Children[0] is LiteralNode { Value: string name }
            ? name
            : null;
        if (syntax is null || !Socordia.Compilation.Extensions.KnownStringSyntaxes.Contains(syntax))
        {
            function.AddError("`@StringSyntax` needs a known syntax name, such as \"Regex\" or \"Json\"");
            return null;
        }

        if (function.Signature.ReturnType.ToString() != "string")
        {
            function.AddError("`@StringSyntax` belongs on a parameter or return value of type `string`");
            return null;
        }

        return syntax;
    }

    // The syntax name of `@StringSyntax("name")` on the parameter, when it is a string literal.
    private static string? StringSyntaxOf(ParameterDeclaration param)
    {
        var attribute = param.Attributes.FirstOrDefault(attribute => attribute.Is("StringSyntax"));

        return attribute is { Children.Count: 1 } && attribute.Children[0] is LiteralNode { Value: string syntax }
            ? syntax
            : null;
    }

    // `@StringSyntax` marks a string parameter with a known syntax name. Any other type, or an unknown name, is an
    // error on the function.
    private static void ValidateStringSyntaxMarker(FunctionDefinition function, ParameterDeclaration param)
    {
        var attribute = param.Attributes.FirstOrDefault(attribute => attribute.Is("StringSyntax"));
        if (attribute is null)
        {
            return;
        }

        var syntax = StringSyntaxOf(param);
        if (syntax is null || !Socordia.Compilation.Extensions.KnownStringSyntaxes.Contains(syntax))
        {
            function.AddError($"`@StringSyntax` needs a known syntax name, such as \"Regex\" or \"Json\"");
            return;
        }

        if (param.Type.ToString() != "string")
        {
            function.AddError("`@StringSyntax` belongs on a parameter of type `string`");
        }
    }

    // The parameter a caller-info attribute names, when the attribute is on the parameter and is a string literal.
    private static string? CallerArgumentNameOf(ParameterDeclaration param, string attributeName)
    {
        var attribute = param.Attributes.FirstOrDefault(attribute => attribute.Is(attributeName));

        return attribute is { Children.Count: 1 } && attribute.Children[0] is LiteralNode { Value: string argumentName }
            ? argumentName
            : null;
    }

    // `@CallerArgumentExpression("name")` and `@CallerArgumentName("name")` name another parameter of the same signature.
    // The parameter they mark has to be an optional string, because an omitted value is what the call fills in; a name
    // that matches no parameter is an error.
    private static void ValidateCallerArgumentMarker(FunctionDefinition function, ParameterDeclaration param,
        string attributeName)
    {
        // Errors go on the function: an attribute keeps its messages in its properties, so they would not reach the list.
        var attribute = param.Attributes.FirstOrDefault(attribute => attribute.Is(attributeName));
        if (attribute is null)
        {
            return;
        }

        var label = $"@{attributeName}";

        if (attribute.Children.Count != 1 || attribute.Children[0] is not LiteralNode { Value: string argumentName })
        {
            function.AddError($"{label} takes the name of a parameter as a string literal.");
            return;
        }

        if (!function.Signature.Parameters.Any(parameter => parameter.Name == argumentName))
        {
            function.AddError($"{label} names '{argumentName}', but this function has no such parameter.");
        }

        if (param.Type.ToString() != "string")
        {
            function.AddError($"{label} can only be used on a parameter of type string.");
        }

        if (param.DefaultValue is null)
        {
            function.AddError($"{label} needs an optional parameter, so the call can leave it out.");
        }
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
                // `async` is a method implementation flag, applied when the method body is compiled.
                Modifier.Async => 0,
                // `extern` only means that the method has no body; the method's attributes are the same.
                Modifier.Extern => 0,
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