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
        foreach (var (_, type) in Mappings.Types)
        {
            if (type.IsInterface)
            {
                continue;
            }

            foreach (var contract in type.Interfaces.OfType<TypeDefOrSpec>())
            {
                // An interface of this compilation is a TypeDef; a generic interface is a TypeSpec. Both carry their
                // members, so the methods that implement them can be marked for the runtime.
                ImplementMembers(type, contract);
            }
        }

        Mappings.Types.Clear();

        return await next.Invoke(context);
    }

    // The runtime maps a member of an interface to a public virtual method of the class with the same name and
    // signature, so the implementing method needs a slot of its own and must not be overridable any further. Without
    // the virtual flag the assembly does not even load ("does not have an implementation").
    private static void ImplementMembers(TypeDef type, TypeDefOrSpec contract)
    {
        var visited = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);
        ImplementMembers(type, contract, visited);
    }

    private static void ImplementMembers(TypeDef type, TypeDefOrSpec contract, HashSet<TypeDesc> visited)
    {
        if (!visited.Add(contract))
        {
            return;
        }

        foreach (var member in contract.Methods)
        {
            if (member.IsStatic)
            {
                continue;
            }

            var implementing = type.Methods.FirstOrDefault(candidate =>
                !candidate.IsStatic
                && candidate.Name == member.Name
                && candidate.ParamSig.Count == member.ParamSig.Count);

            if (implementing is null)
            {
                continue;
            }

            implementing.Attribs |= MethodAttributes.Virtual | MethodAttributes.Final
                                    | MethodAttributes.HideBySig | MethodAttributes.NewSlot;
        }

        foreach (var inherited in contract.Interfaces.OfType<TypeDefOrSpec>())
        {
            ImplementMembers(type, inherited, visited);
        }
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