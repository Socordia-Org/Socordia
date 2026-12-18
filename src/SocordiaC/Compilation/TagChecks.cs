using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;

namespace SocordiaC.Compilation;

// Compile-time checks and runtime checks for type tags.
public static class TagChecks
{
    public static IReadOnlyList<TagDefinition> TagsOf(AstNode? typeNode, TypeDesc baseType, TypeDef containingType)
    {
        if (typeNode is not TaggedTypeName tagged)
        {
            return [];
        }

        var tags = new List<TagDefinition>();
        foreach (var tagName in tagged.Tags)
        {
            var tag = TagTable.Resolve(tagName.Name, baseType, containingType);
            if (tag is not null && tags.All(item => item.Name != tag.Name))
            {
                tags.Add(tag);
            }
        }

        return tags;
    }

    public static IReadOnlyList<TagDefinition> KnownTagsOf(AstNode? expression, BodyCompilation context)
    {
        if (expression is NamedArgument named)
        {
            expression = named.Value;
        }

        if (expression is Identifier id && context.Scope.TryGet<ScopeItem>(id.Name, out var item) && item is not null)
        {
            return item.Tags;
        }

        return [];
    }

    // The checks for one value at one place: a constant is checked at compile time and a non-constant value of a
    // parameter or variable gets a runtime check before it is stored or used. Returns false when a compile-time
    // violation was reported.
    public static bool Validate(Value value, IReadOnlyList<TagDefinition> targetTags, TypeDesc baseType,
        AstNode? sourceExpression, BodyCompilation context, AstNode reportNode, bool isParameter, string name,
        string? functionName)
    {
        if (targetTags.Count == 0)
        {
            return true;
        }

        var containingType = context.Method.Definition.DeclaringType;
        var known = KnownTagsOf(sourceExpression, context);
        var isConstant = TagConditionEvaluator.TryGetConstant(value, out var constant);

        foreach (var tag in targetTags)
        {
            if (known.Any(item => ReferenceEquals(item, tag)
                    || (item.StandardKind is not null && item.StandardKind == tag.StandardKind)))
            {
                continue;
            }

            // An invalid tag was already reported when its type was resolved; do not emit code for it.
            if (!TagRules.Allows(tag, baseType, containingType))
            {
                continue;
            }

            if (isConstant && TagConditionEvaluator.TryEvaluateTag(tag, baseType, constant, out var satisfied))
            {
                if (!satisfied)
                {
                    reportNode.AddError($"Value {FormatValue(constant)} violates tag '{tag.Name}'");
                    return false;
                }

                continue;
            }

            EmitRuntimeCheck(context.Builder, value, baseType, tag, isParameter, name, functionName, context);
        }

        return true;
    }

    // Checks a constant against tags where no runtime check is emitted (a global literal or a returned value).
    public static bool CheckConstantForTags(Value value, IReadOnlyList<TagDefinition> tags, TypeDesc baseType,
        AstNode reportNode, TypeDef containingType)
    {
        if (tags.Count == 0 || !TagConditionEvaluator.TryGetConstant(value, out var constant))
        {
            return true;
        }

        foreach (var tag in tags)
        {
            if (!TagRules.Allows(tag, baseType, containingType))
            {
                continue;
            }

            if (TagConditionEvaluator.TryEvaluateTag(tag, baseType, constant, out var satisfied) && !satisfied)
            {
                reportNode.AddError($"Value {FormatValue(constant)} violates tag '{tag.Name}'");
                return false;
            }
        }

        return true;
    }

    // Checks the constant arguments of a call against the tags of the parameters of the called function. A runtime
    // argument is checked by the callee at entry; only a violating constant is an error at the call site.
    public static void CheckCallConstants(BodyCompilation context, CallExpression node, MethodDesc method,
        int receiverCount, Value[] args)
    {
        var definition = method switch
        {
            MethodSpec spec => spec.Definition,
            MethodDef direct => direct,
            _ => null
        };

        if (definition is null || !Mappings.FunctionNodes.TryGetValue(definition, out var function))
        {
            return;
        }

        var parameters = function.Signature.Parameters.ToList();
        var argumentNodes = node.Arguments.ToList();

        for (var index = 0;
             index < parameters.Count && index < args.Length && index + receiverCount < definition.ParamSig.Count;
             index++)
        {
            var parameterType = definition.ParamSig[index + receiverCount].Type;
            if (parameterType is ByrefType byref)
            {
                parameterType = byref.ElemType;
            }

            var tags = TagsOf(parameters[index].Type, parameterType, definition.Definition.DeclaringType);
            if (tags.Count == 0 || args[index] is not { } argument
                || !TagConditionEvaluator.TryGetConstant(argument, out var constant))
            {
                continue;
            }

            var reportNode = index < argumentNodes.Count ? argumentNodes[index] : (AstNode)node;
            foreach (var tag in tags)
            {
                if (!TagRules.Allows(tag, parameterType, definition.Definition.DeclaringType))
                {
                    continue;
                }

                if (TagConditionEvaluator.TryEvaluateTag(tag, parameterType, constant, out var satisfied)
                    && !satisfied)
                {
                    reportNode.AddError($"Value {FormatValue(constant)} violates tag '{tag.Name}'");
                    break;
                }
            }
        }
    }

    public static void EmitRuntimeCheck(IRBuilder builder, Value value, TypeDesc baseType, TagDefinition tag,
        bool isParameter, string name, string? functionName, BodyCompilation context)
    {
        if (tag.StandardKind == StandardTagKind.NotNull && TagRules.IsValueType(baseType))
        {
            return;
        }

        if (isParameter && TryEmitParameterHelper(builder, value, baseType, tag, name, context))
        {
            return;
        }

        var violation = CreateViolationCondition(builder, value, baseType, tag, context);

        builder.ForkIf(violation, (irBuilder, _) => {
            var exception = isParameter
                ? CreateArgumentException(irBuilder, context,
                    $"Parameter '{name}' of function '{functionName}' violates tag '{tag.Name}'", name)
                : CreateInvalidOperationException(irBuilder, context,
                    $"Variable '{name}' violates tag '{tag.Name}'");

            irBuilder.Emit(new ThrowInst(exception));
        });
    }

    private static Value CreateViolationCondition(IRBuilder builder, Value value, TypeDesc baseType, TagDefinition tag,
        BodyCompilation context)
    {
        if (tag.StandardKind is { } kind)
        {
            return CreateStandardViolation(builder, value, baseType, kind, context);
        }

        if (GetEvaluateMethod(tag, baseType, context) is { } evaluate)
        {
            var condition = builder.CreateCall(evaluate, value);
            return builder.CreateEq(condition, ConstInt.Create(PrimType.Bool, 0));
        }

        // Fallback for a local declaration whose `Evaluate` method was not emitted: compile the condition inline.
        if (tag.Condition is not null)
        {
            var temporary = context.Method.Body!.CreateVar(baseType, Utils.GenerateIdentifier());
            builder.CreateStore(temporary, value);

            var scope = new Scope(context.Scope);
            scope.Add(new VariableScopeItem { Name = tag.ParameterName, Slot = temporary });
            var evalContext = context with { Scope = scope };
            var condition = Utils.CreateValue(tag.Condition, evalContext, expected: PrimType.Bool);

            return builder.CreateEq(condition, ConstInt.Create(PrimType.Bool, 0));
        }

        return ConstInt.Create(PrimType.Bool, 0);
    }

    private static MethodDesc? GetEvaluateMethod(TagDefinition tag, TypeDesc baseType, BodyCompilation context)
    {
        var containingType = context.Method.Definition.DeclaringType;

        if (tag.EvaluateMethod is { } local)
        {
            if (local.GenericParams.Length == 0)
            {
                return local;
            }

            return TagRules.TryBindTypeParameters(tag, baseType, containingType, out var arguments)
                ? local.GetSpec(ImmutableArray.CreateRange(arguments))
                : null;
        }

        var tagType = tag.TagType;
        if (tagType is null)
        {
            return null;
        }

        foreach (var method in tagType.Methods)
        {
            if (method.Name != "Evaluate" || !method.IsStatic || method.ParamSig.Count != 1)
            {
                continue;
            }

            if (method.GenericParams.Count == 0)
            {
                if (method.ParamSig[0].Type == baseType)
                {
                    return method;
                }

                continue;
            }

            if (!TagRules.TryBindTypeParameters(tag, baseType, containingType, out var genericArguments)
                || genericArguments.Length != method.GenericParams.Count
                || !MethodParameterMatches(method, baseType, tag, containingType))
            {
                continue;
            }

            return method.GetSpec(ImmutableArray.CreateRange(genericArguments));
        }

        return null;
    }

    private static bool MethodParameterMatches(MethodDesc method, TypeDesc baseType, TagDefinition tag,
        TypeDef contextType)
    {
        var parameterType = method.ParamSig[0].Type;

        if (tag.TypeParameters.Count == 0)
        {
            return method.GenericParams.Count == 0 && parameterType == baseType;
        }

        if (tag.BaseTypeName is ArrayTypeName)
        {
            return parameterType is ArrayType;
        }

        if (tag.BaseTypeName is GenericTypeName generic && parameterType is TypeDefOrSpec parameter)
        {
            var definition = Utils.FindGenericDefinition(contextType.Module, generic, generic.GenericArguments.Count);
            return definition is not null && ReferenceEquals(parameter.Definition, definition)
                   && method.GenericParams.Count == tag.TypeParameters.Count;
        }

        return false;
    }

    private static Value CreateStandardViolation(IRBuilder builder, Value value, TypeDesc baseType,
        StandardTagKind kind, BodyCompilation context)
    {
        switch (kind)
        {
            case StandardTagKind.NotNull:
                return builder.CreateEq(value, ConstNull.Create());

            case StandardTagKind.NonEmpty:
                return CallStringIsNullOrEmpty(builder, value, context);

            case StandardTagKind.Empty:
            {
                var isNullOrEmpty = CallStringIsNullOrEmpty(builder, value, context);
                return builder.CreateEq(isNullOrEmpty, ConstInt.Create(PrimType.Bool, 0));
            }

            case StandardTagKind.Finite:
            {
                var isFinite = CallFloatPredicate(builder, baseType, "IsFinite", value, context);
                return builder.CreateEq(isFinite, ConstInt.Create(PrimType.Bool, 0));
            }

            case StandardTagKind.Even:
            case StandardTagKind.Odd:
            {
                if (baseType is not PrimType primitive)
                {
                    return ConstInt.Create(PrimType.Bool, 0);
                }

                var one = ConstInt.Create(primitive, 1);
                var masked = builder.CreateAnd(value, one);
                var zero = ConstInt.Create(primitive, 0);
                return kind == StandardTagKind.Even
                    ? builder.CreateNe(masked, zero)
                    : builder.CreateEq(masked, zero);
            }
        }

        var zeroValue = ZeroOf(builder, baseType);
        var isFloat = TagRules.IsFloat(baseType);
        var nan = isFloat ? CallFloatPredicate(builder, baseType, "IsNaN", value, context) : null;

        Value WithNaNs(Value comparison) => nan is null ? comparison : builder.CreateOr(comparison, nan);

        return kind switch
        {
            StandardTagKind.NonZero => WithNaNs(Compare(builder, baseType, value, zeroValue, "==")),
            StandardTagKind.Positive => WithNaNs(Compare(builder, baseType, value, zeroValue, "<=")),
            StandardTagKind.NonNegative => WithNaNs(Compare(builder, baseType, value, zeroValue, "<")),
            StandardTagKind.Negative => WithNaNs(Compare(builder, baseType, value, zeroValue, ">=")),
            StandardTagKind.NonPositive => WithNaNs(Compare(builder, baseType, value, zeroValue, ">")),
            _ => ConstInt.Create(PrimType.Bool, 0)
        };
    }

    private static bool TryEmitParameterHelper(IRBuilder builder, Value value, TypeDesc baseType,
        TagDefinition tag, string name, BodyCompilation context)
    {
        if (tag.StandardKind is not { } kind)
        {
            return false;
        }

        var intOrDecimal = TagRules.IsInteger(baseType) || TagRules.IsDecimal(baseType);
        var floatType = TagRules.IsFloat(baseType);

        string? helperName = null;
        var takesBound = false;
        Type exceptionClr = typeof(ArgumentOutOfRangeException);

        switch (kind)
        {
            case StandardTagKind.NonZero when intOrDecimal:
                helperName = "ThrowIfZero";
                break;
            case StandardTagKind.Positive when intOrDecimal:
                helperName = "ThrowIfNegativeOrZero";
                break;
            case StandardTagKind.NonNegative when intOrDecimal:
                helperName = "ThrowIfNegative";
                break;
            case StandardTagKind.Negative when intOrDecimal:
                helperName = "ThrowIfGreaterThanOrEqual";
                takesBound = true;
                break;
            case StandardTagKind.NonPositive when intOrDecimal:
                helperName = "ThrowIfGreaterThan";
                takesBound = true;
                break;
            case StandardTagKind.Positive when floatType:
                helperName = "ThrowIfLessThanOrEqual";
                takesBound = true;
                break;
            case StandardTagKind.NonNegative when floatType:
                helperName = "ThrowIfLessThan";
                takesBound = true;
                break;
            case StandardTagKind.NonEmpty when TagRules.IsString(baseType):
                helperName = "ThrowIfNullOrEmpty";
                exceptionClr = typeof(ArgumentException);
                break;
            case StandardTagKind.NotNull when !TagRules.IsValueType(baseType):
                helperName = "ThrowIfNull";
                exceptionClr = typeof(ArgumentNullException);
                break;
        }

        if (helperName is null)
        {
            return false;
        }

        var helperType = context.Driver.ModuleResolver.Import(exceptionClr);
        MethodDesc? method = helperType.Methods.FirstOrDefault(candidate =>
            candidate.Name == helperName
            && candidate.IsStatic
            && candidate.ParamSig.Count == (takesBound ? 3 : 2)
            && (kind == StandardTagKind.NotNull
                ? candidate.ParamSig[0].Type == PrimType.Object
                : kind == StandardTagKind.NonEmpty || candidate.GenericParams.Count == 1));

        if (method is null)
        {
            return false;
        }

        if (method.GenericParams.Count > 0)
        {
            method = method.GetSpec(ImmutableArray.Create(baseType));
        }

        var arguments = new List<Value> { value };
        if (takesBound)
        {
            arguments.Add(ZeroOf(builder, baseType));
        }

        arguments.Add(ConstString.Create(name));
        builder.CreateCall(method, [.. arguments]);
        return true;
    }

    private static Value Compare(IRBuilder builder, TypeDesc baseType, Value left, Value right, string op)
    {
        if (TagRules.IsDecimal(baseType))
        {
            if (baseType.TryGetOperator(op, out var method, baseType, baseType) && method is not null)
            {
                return builder.CreateCall(method, left, right);
            }

            return ConstInt.Create(PrimType.Bool, 0);
        }

        if (baseType is PrimType primitive)
        {
            var comparison = primitive == PrimType.Single || primitive == PrimType.Double
                ? op switch
                {
                    "<" => CompareOp.FOlt,
                    ">" => CompareOp.FOgt,
                    "<=" => CompareOp.FOle,
                    ">=" => CompareOp.FOge,
                    "==" => CompareOp.Eq,
                    _ => CompareOp.Ne
                }
                : TagRules.IsUnsignedInteger(primitive)
                    ? op switch
                    {
                        "<" => CompareOp.Ult,
                        ">" => CompareOp.Ugt,
                        "<=" => CompareOp.Ule,
                        ">=" => CompareOp.Uge,
                        "==" => CompareOp.Eq,
                        _ => CompareOp.Ne
                    }
                    : op switch
                    {
                        "<" => CompareOp.Slt,
                        ">" => CompareOp.Sgt,
                        "<=" => CompareOp.Sle,
                        ">=" => CompareOp.Sge,
                        "==" => CompareOp.Eq,
                        _ => CompareOp.Ne
                    };

            return builder.CreateCmp(comparison, left, right);
        }

        return ConstInt.Create(PrimType.Bool, 0);
    }

    private static Value ZeroOf(IRBuilder builder, TypeDesc baseType)
    {
        if (baseType == PrimType.Single)
        {
            return ConstFloat.CreateS(0);
        }

        if (baseType == PrimType.Double)
        {
            return ConstFloat.CreateD(0);
        }

        if (baseType is PrimType primitive)
        {
            return ConstInt.Create(primitive, 0);
        }

        return builder.CreateDefaultOf(baseType);
    }

    private static Value CallFloatPredicate(IRBuilder builder, TypeDesc baseType, string name, Value value,
        BodyCompilation context)
    {
        var typeName = baseType == PrimType.Single ? "Single" : "Double";
        var method = context.Driver.Compilation.Module.Resolver.FindMethod($"System.{typeName}::{name}", [value]);
        return builder.CreateCall(method, value);
    }

    private static Value CallStringIsNullOrEmpty(IRBuilder builder, Value value, BodyCompilation context)
    {
        var method = context.Driver.Compilation.Module.Resolver.FindMethod("System.String::IsNullOrEmpty", [value]);
        return builder.CreateCall(method, value);
    }

    private static Value CreateInvalidOperationException(IRBuilder builder, BodyCompilation context, string message)
    {
        var type = context.Driver.ModuleResolver.Import(typeof(InvalidOperationException));
        var ctor = type.FindMethod(".ctor", new MethodSig(PrimType.Void, [new TypeSig(PrimType.String)]));
        return builder.CreateNewObj(ctor!, ConstString.Create(message));
    }

    private static Value CreateArgumentException(IRBuilder builder, BodyCompilation context, string message,
        string parameterName)
    {
        var type = context.Driver.ModuleResolver.Import(typeof(ArgumentException));
        var ctor = type.FindMethod(".ctor", new MethodSig(PrimType.Void,
            [new TypeSig(PrimType.String), new TypeSig(PrimType.String)]));
        return builder.CreateNewObj(ctor!, ConstString.Create(message), ConstString.Create(parameterName));
    }

    private static string FormatValue(object? constant) => constant switch
    {
        null => "none",
        string text => "\"" + text + "\"",
        bool flag => flag ? "true" : "false",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => constant.ToString() ?? string.Empty
    };
}
