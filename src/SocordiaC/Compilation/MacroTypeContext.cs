using System.Reflection;
using Cilica.AsmIO;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Compilation;

// Reads a type's members and interfaces from the compiler's type system so a typed macro body can ask
// `#hasMember` and `#implements` at compile time.
public static class MacroTypeContext
{
    public static MacroTypeInfo From(TypeDesc type)
    {
        var members = new HashSet<string>(StringComparer.Ordinal);
        var interfaces = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            for (var current = type; current is not null; current = current.BaseType)
            {
                foreach (var method in current.Methods)
                {
                    members.Add(method.Name);
                    if (method.Name.StartsWith("get_", StringComparison.Ordinal)
                        || method.Name.StartsWith("set_", StringComparison.Ordinal))
                    {
                        members.Add(method.Name[4..]);
                    }
                }

                foreach (var field in current.Fields)
                {
                    members.Add(field.Name);
                }

                foreach (var iface in current.Interfaces)
                {
                    AddInterface(iface, interfaces);
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            // Some type descriptions (for example primitives) cannot list their members. Fall back to reflection on
            // the runtime type, which knows their members and interfaces.
            return FromReflection(type.Name) ?? MacroTypeInfo.FromName(type.Name);
        }

        return new MacroTypeInfo(type.Name, members, interfaces);
    }

    // Builds the type details from a runtime type that shares the compiler's simple name, for type descriptions the
    // compiler cannot enumerate itself (for example `String` and `Int32`).
    private static MacroTypeInfo? FromReflection(string name)
    {
        var runtime = Type.GetType("System." + name) ?? Type.GetType(name);
        if (runtime is null)
        {
            return null;
        }

        var members = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in runtime.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
        {
            members.Add(member.Name);
        }

        var interfaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var iface in runtime.GetInterfaces())
        {
            AddInterfaceName(iface, interfaces);
        }

        return new MacroTypeInfo(name, members, interfaces);
    }

    private static void AddInterfaceName(Type iface, HashSet<string> interfaces)
    {
        interfaces.Add(iface.Name);
        if (!string.IsNullOrEmpty(iface.Namespace))
        {
            interfaces.Add($"{iface.Namespace}.{iface.Name}");
        }
    }

    private static void AddInterface(TypeDesc iface, HashSet<string> interfaces)
    {
        interfaces.Add(iface.Name);
        if (!string.IsNullOrEmpty(iface.Namespace))
        {
            interfaces.Add($"{iface.Namespace}.{iface.Name}");
        }

        foreach (var inherited in iface.Interfaces)
        {
            AddInterface(inherited, interfaces);
        }
    }
}
