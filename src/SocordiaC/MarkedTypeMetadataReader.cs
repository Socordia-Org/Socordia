using Cilica.AsmIO;
using Socordia.CodeAnalysis;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC;

// Reads the types a referenced library declares with a marker attribute, so `references: true` can collect them. The
// library is read the same way the tag declarations are read.
public static class MarkedTypeMetadataReader
{
    // The types of every referenced assembly that carry the marker, in the order the references are listed.
    public static IEnumerable<TypeDef> Read(Driver context, IEnumerable<string> assemblyPaths, string marker)
    {
        var markerName = marker + "Attribute";

        foreach (var path in assemblyPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // The runtime's core library is already loaded in this process and carries no marked types.
            if (Path.GetFileName(path).Equals("System.Private.CoreLib.dll", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!File.Exists(path))
                continue;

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
                if (type.FullName is null || !type.GetCustomAttributesData().Any(data => data.AttributeType.Name == markerName))
                    continue;

                if (context.Compilation.Module.Resolver.FindType(type.FullName) is TypeDef definition)
                    yield return definition;
            }
        }
    }

    private static IEnumerable<Type> ExportedTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }
}
