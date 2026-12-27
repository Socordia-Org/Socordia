using Socordia.CodeAnalysis;
using Cilica;
using Cilica.AsmIO;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC;

// Reads the tag declarations a referenced library emitted as types with TagAttribute.
public static class TagMetadataReader
{
    private const string AttributeName = "Socordia.Core.CompilerService.TagAttribute";

    public static IEnumerable<TagDefinition> Read(Driver context, IEnumerable<string> assemblyPaths,
        List<Message> messages)
    {
        foreach (var path in assemblyPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // The runtime's core library is already loaded in this process and carries no tag declarations, so it is
            // not loaded again; loading it a second time fails and is reported as an error for every build.
            if (Path.GetFileName(path).Equals("System.Private.CoreLib.dll", StringComparison.OrdinalIgnoreCase))
                continue;

            Assembly assembly;
            try
            {
                if (!File.Exists(path))
                    continue;

                assembly = ReferenceLoader.Load(path);
            }
            catch (Exception exception)
            {
                messages.Add(Message.Error($"The library '{Path.GetFileName(path)}' could not be read: "
                                           + $"{exception.Message}"));
                continue;
            }

            var isBaseLibrary = string.Equals(assembly.GetName().Name, "Socordia.Base", StringComparison.Ordinal);

            foreach (var type in ExportedTypes(assembly))
            {
                foreach (var data in type.GetCustomAttributesData())
                {
                    if (data.AttributeType.FullName != AttributeName
                        || data.ConstructorArguments.Count < 4
                        || data.ConstructorArguments[0].Value is not string name
                        || data.ConstructorArguments[1].Value is not string baseTypeSource
                        || data.ConstructorArguments[2].Value is not string parameterName
                        || data.ConstructorArguments[3].Value is not string typeParametersSource)
                    {
                        continue;
                    }

                    var baseType = TagSourceParser.ParseTypeName(baseTypeSource, messages);
                    if (baseType is null)
                    {
                        messages.Add(Message.Error($"Tag '{name}' of '{assembly.GetName().Name}' could not be read."));
                        continue;
                    }

                    StandardTagKind? kind = isBaseLibrary
                        && StandardTags.IsStandardDeclaration(name, baseType, out var known)
                        ? known
                        : null;

                    var typeParameters = typeParametersSource.Split(',',
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                    yield return new TagDefinition
                    {
                        Name = name,
                        ParameterName = parameterName,
                        TypeParameters = typeParameters,
                        BaseTypeName = baseType,
                        StandardKind = kind,
                        TagType = type.FullName is { } full
                            ? context.Compilation.Module.Resolver.FindType(full) as TypeDefOrSpec
                            : null
                    };
                }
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
