using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.Semantics.Types;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation;

// Builds an expression tree from an expression lambda with the factory methods of System.Linq.Expressions. The tree is
// created when the code runs, so the body is not evaluated at that point. Parameters, captured variables, integer and bool
// literals, the binary operators and unary minus are supported. Anything else is reported at its node.
public static class ExpressionTreeLowering
{
    private const string ExpressionFactory = "System.Linq.Expressions.Expression";

    // The Socordia binary operators and the factory method of each one in System.Linq.Expressions.
    private static readonly Dictionary<string, string> BinaryFactories = new()
    {
        ["+"] = "Add",
        ["-"] = "Subtract",
        ["*"] = "Multiply",
        ["/"] = "Divide",
        ["=="] = "Equal",
        ["!="] = "NotEqual",
        ["<"] = "LessThan",
        ["<="] = "LessThanOrEqual",
        [">"] = "GreaterThan",
        [">="] = "GreaterThanOrEqual",
    };

    public static Value Lower(LambdaExpression lambda, BodyCompilation compilation, TypeDesc delegateType) =>
        LowerBody(lambda.Parameters, lambda.Body, compilation, delegateType);

    // The short form: the expression is the body of a parameterless lambda, so it is lowered without a lambda node.
    public static Value LowerBody(AstNode body, BodyCompilation compilation, TypeDesc delegateType) =>
        LowerBody([], body, compilation, delegateType);

    private static Value LowerBody(IEnumerable<ParameterDeclaration> lambdaParameters, AstNode bodyNode,
        BodyCompilation compilation, TypeDesc delegateType)
    {
        var resolver = compilation.Driver.Compilation.Module.Resolver;
        var parameterType = resolver.Import(typeof(System.Linq.Expressions.ParameterExpression));
        var declaringType = compilation.Method.Definition.DeclaringType;

        var parameters = new Dictionary<string, Value>();
        var parameterValues = new List<Value>();
        foreach (var parameter in lambdaParameters)
        {
            var type = Utils.GetTypeFromNode(parameter.Type, declaringType, parameter, compilation.Method.GenericParams);
            if (type is null)
            {
                parameter.AddError($"The type of parameter '{parameter.Name}' is not known");
                return new Undef(PrimType.Void);
            }

            var created = CreateParameter(type, parameter.Name, compilation, resolver);
            parameters[parameter.Name] = created;
            parameterValues.Add(created);
        }

        var body = BuildNode(bodyNode, compilation, parameters);
        if (body is null)
        {
            return new Undef(PrimType.Void);
        }

        // Expression.Lambda<TDelegate>(body, ParameterExpression[]): the overload whose second argument is an array.
        var builder = compilation.Builder;
        var array = builder.CreateNewArray(parameterType, ConstInt.CreateI(parameterValues.Count));
        for (var index = 0; index < parameterValues.Count; index++)
        {
            builder.CreateArrayStore(array, ConstInt.CreateI(index), parameterValues[index], parameterType, false);
        }

        var factory = resolver.FindType(ExpressionFactory);
        var lambdaDefinition = Utils.StaticMethods(factory)
            .Single(method => method.Name == "Lambda" && Utils.MethodTypeParameters(method).Count == 1
                && method.ParamSig.Count == 2 && method.ParamSig[1].Type is ArrayType);
        return builder.CreateCall(lambdaDefinition.GetSpec([delegateType]), [body, array]);
    }

    // Expression.Parameter(typeof(T), name), stored in a local so every use of the parameter reads the same tree node.
    private static Value CreateParameter(TypeDesc type, string name, BodyCompilation compilation, ModuleResolver resolver)
    {
        var builder = compilation.Builder;
        var typeValue = LoadType(type, builder, resolver);
        var factory = resolver.FindType(ExpressionFactory);
        var parameterFactory = Utils.StaticMethods(factory)
            .Single(method => method.Name == "Parameter" && method.ParamSig.Count == 2);
        return builder.CreateCall(parameterFactory, [typeValue, ConstString.Create(name)]);
    }

    // Expression.Constant(boxedValue, typeof(T)): the literal is boxed, so the tree keeps its value and its type.
    private static Value CreateConstant(Value literal, BodyCompilation compilation)
    {
        var builder = compilation.Builder;
        var resolver = compilation.Driver.Compilation.Module.Resolver;
        var type = literal.ResultType!;
        var boxed = builder.CreateBox(type, literal);
        var factory = resolver.FindType(ExpressionFactory);
        var constantFactory = Utils.StaticMethods(factory)
            .Single(method => method.Name == "Constant" && method.ParamSig.Count == 2);
        return builder.CreateCall(constantFactory, [boxed, LoadType(type, builder, resolver)]);
    }

    // Expression.PropertyOrField(Expression.Constant(box), "Value"): the box is read when the tree runs, not when it is built.
    private static Value CaptureOf(VariableScopeItem captured, FieldDef boxField, BodyCompilation compilation)
    {
        var builder = compilation.Builder;
        var resolver = compilation.Driver.Compilation.Module.Resolver;
        var box = builder.CreateLoad(captured.Slot);
        var boxed = builder.CreateBox(box.ResultType!, box);
        var boxType = box.ResultType!;
        var constant = Utils.StaticMethods(resolver.FindType(ExpressionFactory))
            .Single(method => method.Name == "Constant" && method.ParamSig.Count == 2);
        var constantValue = builder.CreateCall(constant, [boxed, LoadType(boxType, builder, resolver)]);

        var propertyOrField = Utils.StaticMethods(resolver.FindType(ExpressionFactory))
            .Single(method => method.Name == "PropertyOrField" && method.ParamSig.Count == 2);
        return builder.CreateCall(propertyOrField, [constantValue, ConstString.Create(boxField.Name)]);
    }

    private static Value? BuildNode(AstNode node, BodyCompilation compilation, Dictionary<string, Value> parameters)
    {
        switch (node)
        {
            case Identifier id when parameters.TryGetValue(id.Name, out var parameter):
                return parameter;

            // A variable of the enclosing function that a lambda reads lives in a box. The tree holds the box as a constant
            // and reads its value field, so the tree sees the variable's current value, as the delegate does.
            case Identifier id when compilation.Scope.TryGet<ScopeItem>(id.Name, out var item)
                && item is VariableScopeItem { BoxField: { } boxed } captured:
                return CaptureOf(captured, boxed, compilation);

            case LiteralNode { Value: int or long } literal:
                return CreateConstant(Utils.CreateLiteral(literal.Value), compilation);

            case LiteralNode { Value: bool flag }:
                return CreateConstant(Utils.CreateLiteral(flag), compilation);

            case BinaryOperatorExpression { Operator: var op } binary when BinaryFactories.ContainsKey(op):
                var left = BuildNode(binary.Left, compilation, parameters);
                var right = BuildNode(binary.Right, compilation, parameters);
                if (left is null || right is null)
                {
                    return null;
                }

                var resolver = compilation.Driver.Compilation.Module.Resolver;
                var method = Utils.StaticMethods(resolver.FindType(ExpressionFactory))
                    .Single(candidate => candidate.Name == BinaryFactories[op] && candidate.ParamSig.Count == 2);
                return compilation.Builder.CreateCall(method, [left, right]);

            // A call of a free function of this program becomes a call node: Expression.Call(methodInfo, arguments).
            case CallExpression call when call.TypeArguments.Count == 0
                && FreeFunction(call, compilation) is { } target:
                // Calls are not yet supported: the method handle does not verify, so the call is reported at its node.
                call.AddError("A call cannot be used in an expression tree yet");
                return null;

            case UnaryOperatorExpression { Operator: "-" } negation:
                var operand = BuildNode(negation.Operand, compilation, parameters);
                if (operand is null)
                {
                    return null;
                }

                var negate = Utils.StaticMethods(compilation.Driver.Compilation.Module.Resolver
                        .FindType(ExpressionFactory))
                    .Single(candidate => candidate.Name == "Negate" && candidate.ParamSig.Count == 1);
                return compilation.Builder.CreateCall(negate, [operand]);

            default:
                node.AddError("This expression cannot be used in an expression tree in this version");
                return null;
        }
    }

    // The static method of the program's type that the call names, with the same number of parameters as the call has
    // arguments. A local value of that name is not a function, so it is not a target.
    private static MethodDef? FreeFunction(CallExpression call, BodyCompilation compilation)
    {
        if (compilation.Scope.TryGet<ScopeItem>(call.Callee.Name, out _))
        {
            return null;
        }

        var declaring = compilation.Method.Definition.DeclaringType;
        var count = call.Arguments.Count();
        return declaring.Methods.FirstOrDefault(method => method.Name == call.Callee.Name
            && method.IsStatic && method.ParamSig.Count == count);
    }

    private static Value LoadType(TypeDesc type, IRBuilder builder, ModuleResolver resolver)
    {
        var ldToken = builder.Emit(new CilIntrinsic.LoadHandle(resolver, type));
        var fromHandle = resolver.Import(typeof(Type)).FindMethod("GetTypeFromHandle")!;
        return builder.Emit(new CallInst(fromHandle, [ldToken]));
    }
}

