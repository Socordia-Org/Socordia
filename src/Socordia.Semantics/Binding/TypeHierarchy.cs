using Cilica.AsmIO;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Looks up members along a type's inheritance chain. The rules cover instance methods, inherited fields and the
/// substituted fields a generic base contributes, so the compiler and the language server see the same members.
/// </summary>
public static class TypeHierarchy
{
    /// <summary>
    /// Returns the instance methods a type offers: its own first, then the ones of its base class or of the interfaces
    /// it inherits.
    /// </summary>
    /// <param name="type">The type whose methods are collected.</param>
    /// <returns>The instance methods in declaration order, without duplicates from repeated interface paths.</returns>
    public static IEnumerable<MethodDesc> InstanceMethods(TypeDesc type)
    {
        var result = new List<MethodDesc>();
        CollectInstanceMethods(type, result, new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance));
        return result;
    }

    /// <summary>
    /// Finds a field declared on the type or inherited from a base class.
    /// </summary>
    /// <param name="type">The type to search.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The field, or <see langword="null"/> when no type in the chain declares it.</returns>
    public static FieldDesc? FindField(TypeDesc type, string name)
    {
        var visited = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);

        for (TypeDesc? current = type; current is TypeDefOrSpec declared && visited.Add(declared);
             current = declared.BaseType)
        {
            if (declared.FindField(name, false) is { } field)
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the fields of a type and its bases, with the substitutions of a generic type applied to the inherited
    /// ones.
    /// </summary>
    /// <param name="type">The type whose fields are collected.</param>
    /// <returns>The fields of the type and its base classes in inheritance order.</returns>
    public static IReadOnlyList<FieldDesc> InstanceFields(TypeDesc type)
    {
        var result = new List<FieldDesc>();
        var visited = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);

        for (TypeDesc? current = type; current is TypeDefOrSpec declared && visited.Add(declared);
             current = declared.BaseType)
        {
            result.AddRange(declared.Fields);
        }

        return result;
    }

    private static void CollectInstanceMethods(TypeDesc type, List<MethodDesc> result, HashSet<TypeDesc> visited)
    {
        if (type is not TypeDefOrSpec declared || !visited.Add(declared))
        {
            return;
        }

        result.AddRange(declared.Methods);

        if (declared.IsInterface)
        {
            foreach (var inherited in declared.Interfaces.OfType<TypeDefOrSpec>())
            {
                CollectInstanceMethods(inherited, result, visited);
            }
        }
        else if (declared.BaseType is { } baseType)
        {
            CollectInstanceMethods(baseType, result, visited);
        }
    }
}
