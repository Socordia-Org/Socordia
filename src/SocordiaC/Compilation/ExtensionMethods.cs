using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using System.Collections.Immutable;
using System.Reflection;

namespace SocordiaC.Compilation;

// Extension methods are static methods that take their receiver as the first parameter and carry the runtime's
// ExtensionAttribute. They come from two places: the `implement` blocks of this compilation that target a type of
// another assembly, and the static classes of the referenced assemblies.
public static class ExtensionMethods
{
    private static readonly List<MethodDef> Own = [];
    private static readonly List<MethodDef> OwnOperators = [];
    private static readonly List<ModuleDef> References = [];
    private static Dictionary<string, List<MethodDef>>? _referenced;
    private static Dictionary<string, List<MethodDef>>? _referencedOperators;

    public static void Reset(IEnumerable<ModuleDef> references)
    {
        Own.Clear();
        OwnOperators.Clear();
        References.Clear();
        References.AddRange(references);
        _referenced = null;
        _referencedOperators = null;
    }

    public static void Register(MethodDef method) => Own.Add(method);

    // An operator written in an `implement` block of a foreign type is a static special-name method of the holder class.
    public static void RegisterOperator(MethodDef method) => OwnOperators.Add(method);

    // The operator methods with the given CIL name that no type declares itself: the ones this compilation adds to a
    // foreign type, and the ones the holder classes of the references declare.
    public static IEnumerable<MethodDef> OperatorsNamed(string cilName)
    {
        foreach (var method in OwnOperators)
        {
            if (method.Name == cilName)
            {
                yield return method;
            }
        }

        if (ReferencedOperators().TryGetValue(cilName, out var found))
        {
            foreach (var method in found)
            {
                yield return method;
            }
        }
    }

    // The operator methods in scope at the node. Without a node, as in an operator table built before the body, the
    // scope is not known and every operator counts.
    public static IEnumerable<MethodDef> OperatorsNamedInScope(string cilName, AstNode? at) =>
        OperatorsNamed(cilName).Where(method => at is null || Utils.IsExtensionInScope(at, method.DeclaringType.Namespace));

    // Operators of the referenced holder classes. Only an extension holder is read: the types of a library declare
    // their own operators, which the lookup on the type finds.
    private static Dictionary<string, List<MethodDef>> ReferencedOperators()
    {
        if (_referencedOperators is not null)
        {
            return _referencedOperators;
        }

        var result = new Dictionary<string, List<MethodDef>>(StringComparer.Ordinal);

        foreach (var module in References)
        {
            foreach (var type in module.TypeDefs)
            {
                if (!type.Attribs.HasFlag(TypeAttributes.Abstract) || !type.Attribs.HasFlag(TypeAttributes.Sealed)
                    || !type.GetCustomAttribs(false).Any(attribute =>
                        attribute.Constructor.DeclaringType is { Name: "ExtensionAttribute" }))
                {
                    continue;
                }

                foreach (var method in type.Methods)
                {
                    if (method is { IsStatic: true, IsPublic: true, IsSpecialName: true }
                        && method.Name.StartsWith("op_", StringComparison.Ordinal))
                    {
                        if (!result.TryGetValue(method.Name, out var list))
                        {
                            result[method.Name] = list = [];
                        }

                        list.Add(method);
                    }
                }
            }
        }

        return _referencedOperators = result;
    }

    public static bool IsExtension(MethodDef method) => Own.Contains(method);

    // The extension methods with the given name, from this compilation first.
    public static IEnumerable<MethodDef> Named(string name)
    {
        foreach (var method in Own)
        {
            if (method.Name == name)
            {
                yield return method;
            }
        }

        if (ReferencedMethods().TryGetValue(name, out var found))
        {
            foreach (var method in found)
            {
                yield return method;
            }
        }
    }

    // The extension methods with the given name that are in scope where they are used: declared by the document or
    // imported.
    public static IEnumerable<MethodDef> NamedInScope(string name, AstNode at) =>
        Named(name).Where(method => Utils.IsExtensionInScope(at, method.DeclaringType.Namespace));

    private static Dictionary<string, List<MethodDef>> ReferencedMethods()
    {
        if (_referenced is not null)
        {
            return _referenced;
        }

        var result = new Dictionary<string, List<MethodDef>>(StringComparer.Ordinal);

        foreach (var module in References)
        {
            foreach (var type in module.TypeDefs)
            {
                // Only a static class (abstract and sealed) can hold extension methods.
                if (!type.Attribs.HasFlag(TypeAttributes.Abstract) || !type.Attribs.HasFlag(TypeAttributes.Sealed))
                {
                    continue;
                }

                foreach (var method in type.Methods)
                {
                    if (method is { IsStatic: true, IsPublic: true } && method.ParamSig.Count > 0 && HasExtensionMark(method))
                    {
                        if (!result.TryGetValue(method.Name, out var list))
                        {
                            result[method.Name] = list = [];
                        }

                        list.Add(method);
                    }
                }
            }
        }

        return _referenced = result;
    }

    private static bool HasExtensionMark(MethodDef method) =>
        method.GetCustomAttribs(false).Any(attribute =>
            attribute.Constructor.DeclaringType is { Name: "ExtensionAttribute" });

    // The method with its type parameters bound from the receiver alone, or null when the receiver does not fit the
    // first parameter or leaves a type parameter open. Used where there are no other arguments to infer from.
    public static MethodDesc? SpecializeFor(MethodDesc method, TypeDesc receiver)
    {
        if (method.ParamSig.Count == 0)
        {
            return null;
        }

        var generics = Utils.MethodTypeParameters(method);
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

    // The operator with its type parameters bound from all its operands, or null when an operand does not fit or a type
    // parameter stays open. Each operand must then equal its parameter exactly, as for a non-generic operator.
    public static MethodDesc? SpecializeForOperands(MethodDesc method, TypeDesc[] operands)
    {
        if (method.ParamSig.Count != operands.Length)
        {
            return null;
        }

        var generics = Utils.MethodTypeParameters(method);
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

        // Binding may accept an implicit conversion; an operator is only used when each operand is its parameter type.
        for (var index = 0; index < operands.Length; index++)
        {
            if (specialized.ParamSig[index].Type != operands[index])
            {
                return null;
            }
        }

        return specialized;
    }

    // The generic type as the actual type sees it: itself, a base class or an implemented interface that is an
    // instance of the definition. An array is a sequence of its element type, as `List<T>` is.
    public static TypeSpec? ViewAs(TypeDesc actual, TypeDef definition)
    {
        if (actual is TypeSpec spec && ReferenceEquals(spec.Definition, definition))
        {
            return spec;
        }

        if (actual is ArrayType array)
        {
            return ImplicitTypeCastTable.IsArraySequence(definition)
                ? definition.GetSpec([array.ElemType]) as TypeSpec
                : null;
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
                return pattern == actual || ImplicitTypeCastTable.CanAssignTo(actual, pattern);
        }
    }
}
