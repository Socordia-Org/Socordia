using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC.Compilation.Listeners.Body;

namespace SocordiaC.Compilation;

// Lowers an interpolated string the way C# 10 does: a DefaultInterpolatedStringHandler is built with the literal length
// and the number of holes, each text part is appended with AppendLiteral, each hole with AppendFormatted<T>, and the
// result is taken with ToStringAndClear.
public static class InterpolatedStringLowering
{
    private const string HandlerName = "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler";

    public static Value Lower(InterpolatedStringExpression interpolated, BodyCompilation compilation,
        TypeDesc? expected = null)
    {
        // Constant holes are folded at compile time into one string literal, so the string is not built at run time.
        if (expected is not TypeDefOrSpec && TryFoldConstant(interpolated, compilation) is { } folded)
        {
            return Utils.CompileTimeString(folded);
        }

        // A parameter whose type is a handler (`@InterpolatedStringHandler` on the struct) receives that type instead of
        // the default handler, so its own constructor and append methods are used.
        if (expected is TypeDefOrSpec target && IsInterpolatedStringHandler(target))
        {
            return LowerWithHandler(interpolated, target, compilation);
        }

        var builder = compilation.Builder;
        var module = compilation.Driver.Compilation.Module;
        var resolver = module.Resolver;

        var literalLength = interpolated.Parts.OfType<InterpolatedStringText>().Sum(part => part.Text.Length);
        var holeCount = interpolated.Parts.OfType<InterpolatedStringHole>().Count();

        var handlerType = resolver.FindType(HandlerName);
        if (handlerType is null)
        {
            interpolated.AddError("Interpolated strings need System.Runtime.CompilerServices.DefaultInterpolatedStringHandler");
            return new Undef(PrimType.Void);
        }

        var constructor = handlerType.FindMethod(".ctor",
            new MethodSig(default, [PrimType.Int32, PrimType.Int32]));
        if (constructor is null)
        {
            interpolated.AddError("No constructor of DefaultInterpolatedStringHandler takes a literal length and a hole count");
            return new Undef(PrimType.Void);
        }

        var handler = compilation.Method.Body!.CreateVar(handlerType, Utils.GenerateIdentifier());
        builder.CreateStore(handler, builder.CreateNewObj(constructor, ConstInt.CreateI(literalLength),
            ConstInt.CreateI(holeCount)));

        foreach (var part in interpolated.Parts)
        {
            switch (part)
            {
                case InterpolatedStringText text:
                    AppendLiteral(handlerType, handler, text.Text, interpolated, compilation);
                    break;
                case InterpolatedStringHole hole:
                    if (!AppendHole(handlerType, handler, hole, compilation))
                    {
                        return new Undef(PrimType.Void);
                    }

                    break;
            }
        }

        var toString = handlerType.FindMethod("ToStringAndClear");
        return builder.CreateCall(toString!, handler);
    }

    // The text of the string when every hole is a constant with a single unambiguous text, otherwise null. A hole with a
    // format or an alignment is not folded, because its text depends on the formatting rules of the runtime.
    private static string? TryFoldConstant(InterpolatedStringExpression interpolated, BodyCompilation compilation)
    {
        var builder = new System.Text.StringBuilder();

        foreach (var part in interpolated.Parts)
        {
            switch (part)
            {
                case InterpolatedStringText text:
                    builder.Append(text.Text);
                    break;
                case InterpolatedStringHole { Format: null, Alignment: null, Value: LiteralNode { Value: string or bool or char } literal }:
                    builder.Append(literal.Value switch
                    {
                        bool b => b ? "True" : "False",
                        char c => c.ToString(),
                        string s => s,
                        _ => throw new InvalidOperationException()
                    });
                    break;
                case InterpolatedStringHole { Format: null, Alignment: null } hole
                    when ConstantValueOf(hole.Value, compilation) is { } number:
                    builder.Append(number.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    break;
                default:
                    return null;
            }
        }

        return builder.ToString();
    }

    // The value of an integer expression that the compiler folds to a constant, or null. The expression is compiled into
    // a block that is removed afterwards, so nothing is emitted for it; only a constant result is used.
    private static long? ConstantValueOf(AstNode expression, BodyCompilation compilation)
    {
        var scratch = compilation.Builder.Method.CreateBlock();
        try
        {
            var scratchCompilation = compilation with { Builder = new IRBuilder(scratch) };
            var value = Utils.CreateValue(expression, scratchCompilation);

            return value is ConstInt { ResultType: PrimType { Kind: TypeKind.Int32 or TypeKind.Int64 or TypeKind.Int16 } } constant
                ? constant.Value
                : null;
        }
        finally
        {
            scratch.Remove();
        }
    }

    // True when the type carries the `InterpolatedStringHandler` attribute, which a struct gets from the annotation.
    public static bool IsInterpolatedStringHandler(TypeDefOrSpec type)
    {
        return type.Definition is TypeDef definition && Mappings.InterpolatedStringHandlers.Contains(definition);
    }

    // The handler of the target type: its constructor takes the literal length and the hole count, its appends are named
    // AppendLiteral and AppendFormatted, and the result is the handler's own ToStringAndClear. Each append is bound
    // through the handler type, so a user handler with its own overloads is used as written.
    private static Value LowerWithHandler(InterpolatedStringExpression interpolated, TypeDefOrSpec handlerType,
        BodyCompilation compilation)
    {
        var builder = compilation.Builder;
        var literalLength = interpolated.Parts.OfType<InterpolatedStringText>().Sum(part => part.Text.Length);
        var holeCount = interpolated.Parts.OfType<InterpolatedStringHole>().Count();

        var constructor = handlerType.FindMethod(".ctor",
            new MethodSig(default, [PrimType.Int32, PrimType.Int32]));
        if (constructor is null)
        {
            interpolated.AddError($"'{handlerType.Name}' needs a constructor that takes the literal length and the hole count");
            return new Undef(PrimType.Void);
        }

        var handler = compilation.Method.Body!.CreateVar(handlerType, Utils.GenerateIdentifier());
        builder.CreateStore(handler, builder.CreateNewObj(constructor, ConstInt.CreateI(literalLength),
            ConstInt.CreateI(holeCount)));

        foreach (var part in interpolated.Parts)
        {
            switch (part)
            {
                case InterpolatedStringText text:
                    AppendLiteral(handlerType, handler, text.Text, interpolated, compilation);
                    break;
                case InterpolatedStringHole hole:
                    if (!AppendHole(handlerType, handler, hole, compilation))
                    {
                        return new Undef(PrimType.Void);
                    }

                    break;
            }
        }

        // The handler itself is the value: the parameter receives the handler that was filled, not a string. The
        // constructed handler is loaded from its variable so it is passed by value, as the parameter type expects.
        return builder.CreateLoad(handler);
    }

    private static void AppendLiteral(TypeDesc handlerType, Value handler, string text, AstNode node,
        BodyCompilation compilation)
    {
        var append = handlerType.FindMethod("AppendLiteral");
        if (append is null)
        {
            node.AddError("DefaultInterpolatedStringHandler has no AppendLiteral");
            return;
        }

        compilation.Builder.CreateCall(append, handler, Utils.CompileTimeString(text));
    }

    // A hole is appended with the overload that fits its alignment and format: AppendFormatted<T>(value),
    // (value, format), (value, alignment), or (value, alignment, format), with T the type of the value.
    private static bool AppendHole(TypeDesc handlerType, Value handler, InterpolatedStringHole hole,
        BodyCompilation compilation)
    {
        var value = Utils.CreateValue(hole.Value, compilation);
        if (value is Undef)
        {
            return false;
        }

        var alignment = hole.Alignment is null ? null : Utils.CreateValue(hole.Alignment, compilation);
        if (alignment is not null && alignment is Undef)
        {
            return false;
        }

        var format = hole.Format is null ? null : Utils.CompileTimeString(hole.Format);
        var name = "AppendFormatted";

        // Two overloads have the same count, (value, int) and (value, string), so the match compares each parameter type.
        var generic = Utils.InstanceMethods(handlerType).FirstOrDefault(m => m.Name == name
            && m.ParamSig.Count == ArgumentCount(alignment, format) + 2
            && Utils.MethodTypeParameters(m).Count == 1
            && ParameterTypesFit(m, alignment, format));
        if (generic is null)
        {
            hole.Value.AddError("No AppendFormatted overload fits this hole");
            return false;
        }

        var specialized = generic.GetSpec([value.ResultType]);
        var arguments = new List<Value> { handler, value };
        if (alignment is not null)
        {
            arguments.Add(Utils.ConvertTo(alignment, PrimType.Int32, compilation));
        }

        if (format is not null)
        {
            arguments.Add(format);
        }

        compilation.Builder.CreateCall(specialized, [.. arguments]);
        return true;
    }

    private static int ArgumentCount(Value? alignment, Value? format) =>
        (alignment is null ? 0 : 1) + (format is null ? 0 : 1);

    // The overload's parameters after the value must be an int for the alignment and a string for the format, in order.
    private static bool ParameterTypesFit(MethodDesc method, Value? alignment, Value? format)
    {
        var rest = method.ParamSig.Skip(2).Select(p => p.Type).ToList();
        var expected = new List<TypeDesc>();
        if (alignment is not null)
        {
            expected.Add(PrimType.Int32);
        }

        if (format is not null)
        {
            expected.Add(PrimType.String);
        }

        return rest.Count == expected.Count && rest.Zip(expected).All(pair => pair.First == pair.Second);
    }
}
