using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC.Stages;

public class ImplementInterfacesStage : IHandler<Driver, Driver>
{
    // Resolves the base type and the interfaces once all types of the compilation exist. CollectTypesStage calls this
    // before constraints and fields are resolved, because a constraint check and a field type can depend on the base
    // class and interfaces of an implementing type.
    public static void Prepare(Driver context)
    {
        foreach (var (node, type) in Mappings.Types)
        {
            var hasBaseType = false;

            // An abstract sealed class can be neither extended nor instantiated. `static` also sets both flags, but it is
            // the one allowed combination, so the source modifiers decide here and not the emitted attributes.
            if (node.HasModifier(Modifier.Abstract) && node.HasModifier(Modifier.Sealed)
                && !node.HasModifier(Modifier.Static))
            {
                node.AddError($"Class '{node.Name}' cannot be both abstract and sealed");
            }

            foreach (var impl in node.Implementations)
            {
                // The declaration is the lookup node: the interface names are a property list, not children of the
                // tree, so only through the declaration do the imports of the document reach them.
                var t = Utils.GetTypeFromNode(impl, type, node);

                if (t is not TypeDefOrSpec resolved)
                {
                    // The Void placeholder must not become a base type below. The error GetTypeFromNode puts on the name
                    // is not part of the tree the driver collects errors from, so it is repeated on the declaration.
                    node.AddError($"Type '{impl}' not found");
                    continue;
                }

                if (resolved.IsInterface)
                {
                    if (type.IsInterface && Utils.VarianceViolation(type, resolved, output: true) is { } variance)
                    {
                        node.AddError(variance);
                    }

                    type.Interfaces.Add(resolved);
                }
                else if (!type.IsValueType && !type.IsInterface && !hasBaseType)
                {
                    if (!CanInherit(resolved, type))
                    {
                        // Reported on the declaration: an error on the base name is not part of the tree that the
                        // driver collects errors from, so it would be dropped.
                        node.AddError(InheritanceError(resolved, type));
                        continue;
                    }

                    type.SetBaseType(resolved);
                    hasBaseType = true;
                }
                else if (!type.IsValueType && !type.IsInterface)
                {
                    impl.AddError("A class can only inherit from one base class");
                }
                else
                {
                    impl.AddError(impl + " is not an interface");
                }
            }

            // A struct already has its base type: System.ValueType, which is what makes it a value type. Naming Object
            // again would turn it into a class. An interface has no base type at all.
            if (!type.IsValueType && !type.IsInterface && !hasBaseType)
            {
                type.SetBaseType((TypeDefOrSpec)GetBaseType(node, type, context.Compilation));
            }
        }
    }

    // A sealed class cannot be inherited. A class of another assembly can be inherited only when it is public, so an
    // internal base stays usable from outside but not as a base. Inside the same assembly any class can be a base.
    private static bool CanInherit(TypeDefOrSpec baseType, TypeDefOrSpec derived)
    {
        if (baseType.Attribs.HasFlag(TypeAttributes.Sealed))
        {
            return false;
        }

        var sameAssembly = baseType.Module == derived.Module;
        var isPublic = baseType.Attribs.HasFlag(TypeAttributes.Public);
        return sameAssembly || isPublic;
    }

    private static string InheritanceError(TypeDefOrSpec baseType, TypeDefOrSpec derived)
    {
        if (baseType.Attribs.HasFlag(TypeAttributes.Sealed))
        {
            return $"Class '{derived.Name}' cannot inherit from sealed class '{baseType.Name}'";
        }

        return $"Class '{derived.Name}' cannot inherit from '{baseType.Name}': it is not public in its assembly";
    }

    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var (node, type) in Mappings.Types)
        {
            if (type.IsInterface)
            {
                continue;
            }

            var visited = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);
            foreach (var contract in type.Interfaces.OfType<TypeDefOrSpec>())
            {
                // An interface of this compilation is a TypeDef; a generic interface is a TypeSpec. Both carry their
                // members, so the methods that implement them can be marked for the runtime.
                ImplementMembers(node, type, contract, visited);
            }
        }

        Mappings.Types.Clear();
        Mappings.Enums.Clear();

        return await next.Invoke(context);
    }

    // The runtime maps a member of an interface to a public virtual method of the class with the same name and
    // signature, so the implementing method needs a slot of its own and must not be overridable any further. Without
    // the virtual flag the assembly does not even load ("does not have an implementation").
    private static void ImplementMembers(ClassDeclaration node, TypeDef type, TypeDefOrSpec contract,
        HashSet<TypeDesc> visited)
    {
        if (!visited.Add(contract))
        {
            return;
        }

        foreach (var member in GetMethods(contract))
        {
            if (member.IsStatic)
            {
                if (member.Attribs.HasFlag(MethodAttributes.Abstract)
                    && ValidateStaticMember(node, type, contract, member) is { } implementation)
                {
                    // The runtime binds a static virtual interface member through a MethodImpl row, not by name
                    // alone. Cilica emits that row for every entry in MethodImpls.
                    type.MethodImpls[member] = implementation;
                }

                continue;
            }

            var candidates = type.Methods
                .Where(candidate => !candidate.IsStatic
                                    && candidate.Name == member.Name
                                    && candidate.ParamSig.Count == member.ParamSig.Count)
                .ToList();

            // Overloads differ by their parameter types. Where none compares equal, as with the type parameters of a
            // generic method, every candidate is marked and the runtime picks by signature.
            var exact = candidates.Where(candidate => HasSameParameters(candidate, member)).ToList();

            foreach (var implementing in exact.Count > 0 ? exact : candidates)
            {
                implementing.Attribs |= MethodAttributes.Virtual | MethodAttributes.Final
                                        | MethodAttributes.HideBySig | MethodAttributes.NewSlot;
            }
        }

        foreach (var inherited in contract.Interfaces.OfType<TypeDefOrSpec>())
        {
            ImplementMembers(node, type, inherited, visited);
        }
    }

    private static bool HasSameParameters(MethodDesc candidate, MethodDesc contract) =>
        candidate.ParamSig.Select(parameter => parameter.Type)
            .SequenceEqual(contract.ParamSig.Select(parameter => parameter.Type));

    // TypeSpec hides Methods with a covariant property, so reading it through TypeDesc would lose the substitution
    // of the interface's generic arguments. An instantiated interface must validate against the substituted members.
    private static IReadOnlyList<MethodDesc> GetMethods(TypeDefOrSpec contract) =>
        contract is TypeSpec spec ? spec.Methods : contract.Definition.Methods;

    private static MethodDef? ValidateStaticMember(ClassDeclaration node, TypeDef type, TypeDefOrSpec contract,
        MethodDesc member)
    {
        var staticCandidates = type.Methods
            .Where(candidate => candidate.IsStatic && !candidate.IsConstructor && candidate.Name == member.Name)
            .ToList();

        if (staticCandidates.FirstOrDefault(candidate => MatchesStaticSignature(candidate, member)) is { } match)
        {
            return match;
        }

        if (staticCandidates.Count > 0)
        {
            node.AddError($"Static method '{type.Name}.{member.Name}' does not match the signature of static " +
                          $"interface member '{contract.Name}.{member.Name}'");
            return null;
        }

        if (type.Methods.Any(candidate => !candidate.IsStatic && !candidate.IsConstructor
                                          && candidate.Name == member.Name))
        {
            node.AddError($"Type '{type.Name}' must implement static interface member " +
                          $"'{contract.Name}.{member.Name}' with a static method; an instance member with the " +
                          "same name does not satisfy the contract");
            return null;
        }

        node.AddError($"Type '{type.Name}' does not implement static interface member " +
                      $"'{contract.Name}.{member.Name}'");
        return null;
    }

    private static bool MatchesStaticSignature(MethodDesc candidate, MethodDesc contract)
    {
        if (!candidate.IsStatic || !candidate.Attribs.HasFlag(MethodAttributes.Public))
        {
            return false;
        }

        if (candidate.Name != contract.Name
            || candidate.GenericParams.Count != contract.GenericParams.Count
            || candidate.ReturnType != contract.ReturnType
            || candidate.ParamSig.Count != contract.ParamSig.Count)
        {
            return false;
        }

        for (var index = 0; index < candidate.ParamSig.Count; index++)
        {
            if (candidate.ParamSig[index].Type != contract.ParamSig[index].Type)
            {
                return false;
            }
        }

        return true;
    }

    private static TypeDesc GetBaseType(ClassDeclaration node, TypeDef type, Cilica.Compilation compilation)
    {
        if (node.BaseType == null)
        {
            return compilation.Module.Resolver.Import(typeof(object));
        }

        return Utils.GetTypeFromNode(node.BaseType, type)!;
    }
}
