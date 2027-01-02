using Socordia.CodeAnalysis;
using System.Reflection;
using Socordia.Semantics.Binding;

namespace SocordiaC.Analysis;

// The names a referenced library declares in a module, read from the reference assemblies of the build. The types of the
// module's namespace are names, and so are the static methods and properties of its `Globals` type, which is where a free
// function of a module lives. Only the assemblies the build references are read, so nothing else is loaded.
public static class LibraryNames
{
    public static IEnumerable<string> KnownNamespaces(IEnumerable<string> references)
    {
        var namespaces = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in references)
        {
            Assembly assembly;
            try
            {
                assembly = ReferenceLoader.Load(path);
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var type in ExportedTypes(assembly))
            {
                if (!string.IsNullOrEmpty(type.Namespace))
                    namespaces.Add(type.Namespace);
            }
        }

        return namespaces;
    }

    public static IEnumerable<string> In(string module, IEnumerable<string> references)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in references)
        {
            Assembly assembly;
            try
            {
                assembly = ReferenceLoader.Load(path);
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var type in ExportedTypes(assembly))
            {
                if (type.Namespace == module)
                    names.Add(TypeNameSyntax.StripArity(type.Name));

                if (type.Name == "Globals" && type.Namespace == module)
                {
                    foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    {
                        if (!method.IsSpecialName)
                            names.Add(method.Name);
                    }
                }
            }
        }

        return names;
    }

    private static IEnumerable<Type> ExportedTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type is not null)!;
        }
    }
}
