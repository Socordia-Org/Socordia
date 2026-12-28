using Cilica.AsmIO;
using System.Collections.Immutable;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Infers generic arguments from receivers, operands, call arguments and constructor arguments. The rules match the
/// generic types against the types they stand for, see a generic type as one of its bases or interfaces, and use the
/// shared conversion rules for concrete mismatches. Specializing a method, emitting conversions and checking
/// constraints stay with the compiler.
/// </summary>
public static class GenericInference
{
    /// <summary>
    /// The generic method with its type parameters bound from the receiver alone, or <see langword="null"/> when the
    /// receiver does not fit the first parameter or leaves a type parameter open. Used where there are no other
    /// arguments to infer from.
    /// </summary>
    /// <param name="method">The generic method to specialize.</param>
    /// <param name="receiver">The type of the extension receiver.</param>
    public static MethodDesc? SpecializeForReceiver(MethodDesc method, TypeDesc receiver)
    {
        if (method.ParamSig.Count == 0)
        {
            return null;
        }

        var generics = TypeParameterDefaults.MethodParameters(method);
        var inferred = new Dictionary<int, TypeDesc>();

        if (!Bind(method.ParamSig[0].Type, receiver, inferred))
        {
            return null;
        }

        if (generics.Count == 0)
        {
            return method;
        }

        if (inferred.Count != generics.Count)
        {
            return null;
        }

        var arguments = ImmutableArray.CreateBuilder<TypeDesc>(generics.Count);
        for (var index = 0; index < generics.Count; index++)
        {
            if (!inferred.TryGetValue(index, out var argument))
            {
                return null;
            }

            arguments.Add(argument);
        }

        return method.GetSpec(arguments.ToImmutable());
    }

    /// <summary>
    /// The generic operator with its type parameters bound from all its operands, or <see langword="null"/> when an
    /// operand does not fit, a type parameter stays open or a specialized parameter does not equal its operand exactly.
    /// </summary>
    /// <param name="method">The operator method to specialize.</param>
    /// <param name="operands">The operand types in parameter order.</param>
    public static MethodDesc? SpecializeForOperands(MethodDesc method, TypeDesc[] operands, bool exact = true)
    {
        if (method.ParamSig.Count != operands.Length)
        {
            return null;
        }

        var generics = TypeParameterDefaults.MethodParameters(method);
        var inferred = new Dictionary<int, TypeDesc>();

        for (var index = 0; index < operands.Length; index++)
        {
            if (!Bind(method.ParamSig[index].Type, operands[index], inferred))
            {
                return null;
            }
        }

        MethodDesc specialized = method;

        if (generics.Count > 0)
        {
            if (inferred.Count != generics.Count)
            {
                return null;
            }

            var arguments = ImmutableArray.CreateBuilder<TypeDesc>(generics.Count);
            for (var index = 0; index < generics.Count; index++)
            {
                arguments.Add(inferred[index]);
            }

            specialized = method.GetSpec(arguments.ToImmutable());
        }

        // Binding may accept an implicit conversion; an operator is only used when each operand is its parameter type. A
        // method call accepts a subtype, which is an instance of the parameter type.
        for (var index = 0; index < operands.Length; index++)
        {
            var parameter = specialized.ParamSig[index].Type;
            var fits = parameter == operands[index]
                || (!exact && parameter is TypeSpec parameterSpec && ViewAs(operands[index], parameterSpec.Definition) is not null);
            if (!fits)
            {
                return null;
            }
        }

        return specialized;
    }

    /// <summary>
    /// The generic method with its type parameters bound from all its operands, as a method call binds them. An operand
    /// may be a subtype of its parameter, such as a <c>List&lt;T&gt;</c> for an <c>IEnumerable&lt;T&gt;</c>, so the check is
    /// that each operand is an instance of its specialized parameter type rather than equal to it.
    /// </summary>
    /// <param name="method">The method to specialize.</param>
    /// <param name="operands">The argument types in parameter order.</param>
    public static MethodDesc? SpecializeForArguments(MethodDesc method, TypeDesc[] operands)
    {
        var specialized = SpecializeForOperands(method, operands, exact: false);
        return specialized;
    }

    /// <summary>
    /// The generic type as the actual type sees it: itself, a base class or an implemented interface that is an
    /// instance of the definition. An array is a sequence of its element type, as <c>List&lt;T&gt;</c> is.
    /// </summary>
    /// <param name="actual">The concrete type to view.</param>
    /// <param name="definition">The generic type definition to look for.</param>
    public static TypeSpec? ViewAs(TypeDesc actual, TypeDef definition)
    {
        if (actual is TypeSpec spec && ReferenceEquals(spec.Definition, definition))
        {
            return spec;
        }

        if (actual is ArrayType array)
        {
            if (ConversionRules.IsImmutableArrayDefinition(definition)
                || ConversionRules.IsArraySequence(definition))
            {
                return definition.GetSpec([array.ElemType]) as TypeSpec;
            }

            return null;
        }

        if (actual is not TypeDefOrSpec declared)
        {
            return null;
        }

        foreach (var item in declared.Interfaces)
        {
            if (ViewAs(item, definition) is { } found)
            {
                return found;
            }
        }

        return declared.BaseType is { } baseType ? ViewAs(baseType, definition) : null;
    }

    /// <summary>
    /// Unifies one call argument type with its parameter type and records the inferred method type arguments.
    /// </summary>
    /// <param name="parameterType">The parameter type of the method being called.</param>
    /// <param name="argumentType">The type of the argument at that position.</param>
    /// <param name="methodParameterCount">The number of method type parameters that may be inferred.</param>
    /// <param name="inferred">The collected type arguments by type parameter index; modified in place.</param>
    /// <returns><see langword="true"/> when the argument is compatible with the parameter; otherwise <see langword="false"/>.</returns>
    public static bool TryUnify(TypeDesc parameterType, TypeDesc argumentType, int methodParameterCount,
        Dictionary<int, TypeDesc> inferred)
    {
        switch (parameterType)
        {
            case GenericParamType { IsMethodParam: true } parameter
                when parameter.Index >= 0 && parameter.Index < methodParameterCount:
                if (inferred.TryGetValue(parameter.Index, out var existing))
                {
                    return existing == argumentType;
                }

                inferred[parameter.Index] = argumentType;
                return true;

            case GenericParamType:
                return true;

            case TypeSpec parameterSpec when ViewAs(argumentType, parameterSpec.Definition) is { } argumentSpec
                                                 && parameterSpec.GenericParams.Count == argumentSpec.GenericParams.Count:
                for (var i = 0; i < parameterSpec.GenericParams.Count; i++)
                {
                    if (!TryUnify(parameterSpec.GenericParams[i], argumentSpec.GenericParams[i],
                            methodParameterCount, inferred))
                    {
                        return false;
                    }
                }

                return true;

            case ArrayType parameterArray when argumentType is ArrayType argumentArray:
                return TryUnify(parameterArray.ElemType, argumentArray.ElemType, methodParameterCount, inferred);

            default:
                return true;
        }
    }

    /// <summary>
    /// Infers the type arguments of a generic type from the arguments of a constructor call. The first constructor
    /// whose parameter count fits the arguments and whose parameter types unify with them decides the result. Returns
    /// <see langword="null"/> when the type is not generic, no argument is given or no constructor fits.
    /// </summary>
    /// <param name="definition">The generic type definition to construct.</param>
    /// <param name="argumentTypes">The types of the constructor arguments without the receiver.</param>
    public static ImmutableArray<TypeDesc>? InferTypeArgumentsFromConstructor(TypeDef definition,
        IReadOnlyList<TypeDesc> argumentTypes)
    {
        if (definition.GenericParams.Length == 0 || argumentTypes.Count == 0)
        {
            return null;
        }

        foreach (var constructor in definition.Methods.Where(method =>
                     method.IsConstructor && method.ParamSig.Count == argumentTypes.Count + 1))
        {
            var inferred = new TypeDesc?[definition.GenericParams.Length];
            var fits = true;

            for (var index = 0; index < argumentTypes.Count; index++)
            {
                if (!UnifyConstructor(definition, constructor.ParamSig[index + 1].Type, argumentTypes[index], inferred))
                {
                    fits = false;
                    break;
                }
            }

            if (!fits || inferred.Any(argument => argument is null))
            {
                continue;
            }

            var result = ImmutableArray.CreateBuilder<TypeDesc>(inferred.Length);
            foreach (var argument in inferred)
            {
                result.Add(argument!);
            }

            return result.ToImmutable();
        }

        return null;
    }

    private static bool Bind(TypeDesc pattern, TypeDesc actual, Dictionary<int, TypeDesc> inferred)
    {
        switch (pattern)
        {
            case GenericParamType { IsMethodParam: true } parameter:
                if (inferred.TryGetValue(parameter.Index, out var existing))
                {
                    return existing == actual;
                }

                inferred[parameter.Index] = actual;
                return true;

            case TypeSpec patternSpec:
                if (ViewAs(actual, patternSpec.Definition) is not { } actualSpec
                    || patternSpec.GenericParams.Count != actualSpec.GenericParams.Count)
                {
                    return false;
                }

                for (var index = 0; index < patternSpec.GenericParams.Count; index++)
                {
                    if (!Bind(patternSpec.GenericParams[index], actualSpec.GenericParams[index], inferred))
                    {
                        return false;
                    }
                }

                return true;

            case ArrayType patternArray:
                return actual is ArrayType actualArray && Bind(patternArray.ElemType, actualArray.ElemType, inferred);

            default:
                return pattern == actual || ConversionRules.CanAssignTo(actual, pattern);
        }
    }

    private static bool UnifyConstructor(TypeDef definition, TypeDesc pattern, TypeDesc actual, TypeDesc?[] inferred)
    {
        if (pattern is GenericParamType parameter && !parameter.IsMethodParam
            && parameter.Index < definition.GenericParams.Length)
        {
            if (inferred[parameter.Index] is null)
            {
                inferred[parameter.Index] = actual;
                return true;
            }

            return inferred[parameter.Index] == actual;
        }

        if (pattern is ArrayType patternArray && actual is ArrayType actualArray)
        {
            return UnifyConstructor(definition, patternArray.ElemType, actualArray.ElemType, inferred);
        }

        if (pattern is ByrefType patternByref && actual is ByrefType actualByref)
        {
            return UnifyConstructor(definition, patternByref.ElemType, actualByref.ElemType, inferred);
        }

        if (pattern is TypeSpec patternSpec && actual is TypeSpec actualSpec
            && patternSpec.Definition == actualSpec.Definition
            && patternSpec.GenericParams.Count == actualSpec.GenericParams.Count)
        {
            for (var index = 0; index < patternSpec.GenericParams.Count; index++)
            {
                if (!UnifyConstructor(definition, patternSpec.GenericParams[index], actualSpec.GenericParams[index],
                        inferred))
                {
                    return false;
                }
            }

            return true;
        }

        return pattern == actual || ConversionRules.CanAssignTo(actual, pattern);
    }
}
