using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Binding;
using System.Reflection;

namespace SocordiaC.Compilation;

// Extension methods are static methods that take their receiver as the first parameter and carry the runtime's
// ExtensionAttribute. They come from two places: the `implement` blocks of this compilation that target a type of
// another assembly, and the static classes of the referenced assemblies.
public static class ExtensionMethods
{
    private static readonly List<MethodDef> Own = [];
    private static readonly List<MethodDef> OwnOperators = [];
    private static readonly List<(TypeDesc Target, MethodDef Method)> OwnStaticMembers = [];
    private static readonly List<ModuleDef> References = [];
    private static Dictionary<string, List<MethodDef>>? _referenced;
    private static Dictionary<string, List<MethodDef>>? _referencedOperators;

    public static void Reset(IEnumerable<ModuleDef> references)
    {
        Own.Clear();
        OwnOperators.Clear();
        OwnStaticMembers.Clear();
        References.Clear();
        References.AddRange(references);
        _referenced = null;
        _referencedOperators = null;
    }

    public static void Register(MethodDef method) => Own.Add(method);

    // An operator written in an `implement` block of a foreign type is a static special-name method of the holder class.
    public static void RegisterOperator(MethodDef method) => OwnOperators.Add(method);

    // A static member written in an `implement` block belongs to the target type, although the runtime method lives
    // in the holder class. It takes no receiver and is not an extension method.
    public static void RegisterStatic(TypeDesc target, MethodDef method) =>
        OwnStaticMembers.Add((target, method));

    public static IEnumerable<MethodDef> StaticMembersFor(TypeDesc target, AstNode? at = null)
    {
        foreach (var (memberTarget, method) in OwnStaticMembers)
        {
            if (!TargetsMatch(memberTarget, target))
            {
                continue;
            }

            if (at is not null && !Utils.IsExtensionInScope(at, method.DeclaringType.Namespace))
            {
                continue;
            }

            yield return method;
        }
    }

    private static bool TargetsMatch(TypeDesc left, TypeDesc right)
    {
        if (left is TypeDefOrSpec leftDeclared && right is TypeDefOrSpec rightDeclared)
        {
            return ReferenceEquals(leftDeclared.Definition, rightDeclared.Definition);
        }

        return left == right;
    }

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

    // The method with its type parameters bound from the receiver alone.
    public static MethodDesc? SpecializeFor(MethodDesc method, TypeDesc receiver) =>
        GenericInference.SpecializeForReceiver(method, receiver);

    // The operator with its type parameters bound from all its operands.
    public static MethodDesc? SpecializeForOperands(MethodDesc method, TypeDesc[] operands) =>
        GenericInference.SpecializeForOperands(method, operands);

    // The generic type as the actual type sees it through a base class or implemented interface.
    public static TypeSpec? ViewAs(TypeDesc actual, TypeDef definition) =>
        GenericInference.ViewAs(actual, definition);
}
