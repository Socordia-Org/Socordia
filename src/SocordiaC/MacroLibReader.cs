using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace SocordiaC;

// Reads the string argument of the assembly-level MacroLibAttribute from a file's metadata. No code of the assembly
// is loaded or run, and the file is closed afterwards.
public static class MacroLibReader
{
    private const string AttributeNamespace = "Socordia.Core.CompilerService";
    private const string AttributeName = "MacroLibAttribute";

    public static string? Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            return null;
        }

        var reader = pe.GetMetadataReader();
        foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (!IsMacroLib(reader, attribute))
            {
                continue;
            }

            var blob = reader.GetBlobReader(attribute.Value);
            // A custom attribute blob starts with the prolog 0x0001, followed by the fixed constructor arguments.
            if (blob.ReadUInt16() != 1)
            {
                return null;
            }

            return blob.ReadSerializedString();
        }

        return null;
    }

    private static bool IsMacroLib(MetadataReader reader, CustomAttribute attribute)
    {
        EntityHandle type;
        switch (attribute.Constructor.Kind)
        {
            case HandleKind.MemberReference:
                type = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
                break;
            case HandleKind.MethodDefinition:
                type = reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();
                break;
            default:
                return false;
        }

        return type.Kind switch
        {
            HandleKind.TypeReference => Matches(reader, reader.GetTypeReference((TypeReferenceHandle)type)),
            HandleKind.TypeDefinition => Matches(reader, reader.GetTypeDefinition((TypeDefinitionHandle)type)),
            _ => false
        };
    }

    private static bool Matches(MetadataReader reader, TypeReference type)
    {
        return reader.StringComparer.Equals(type.Name, AttributeName)
               && reader.StringComparer.Equals(type.Namespace, AttributeNamespace);
    }

    private static bool Matches(MetadataReader reader, TypeDefinition type)
    {
        return reader.StringComparer.Equals(type.Name, AttributeName)
               && reader.StringComparer.Equals(type.Namespace, AttributeNamespace);
    }
}
