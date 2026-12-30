using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using SocordiaC.Compilation;

namespace SocordiaC;

// The names of the methods of a referenced library that take `Expression<Func<T>>`; a constructor is named `new`. Only
// the signatures are read, so the dependencies of the library need not be present.
public static class TreeCalleeReader
{
    private const string ValueTree = "Expression`1<Func`1>";

    public static IEnumerable<string> Read(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var image = new PEReader(stream);
        if (!image.HasMetadata)
        {
            return [];
        }

        var metadata = image.GetMetadataReader();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var handle in metadata.MethodDefinitions)
        {
            var method = metadata.GetMethodDefinition(handle);
            if (method.DecodeSignature(new Shape(), null).ParameterTypes.Any(type => type.StartsWith(ValueTree, StringComparison.Ordinal)))
            {
                var name = metadata.GetString(method.Name);
                var arity = method.DecodeSignature(new Shape(), null).ParameterTypes.Length;
                names.Add(Utils.TreeCalleeKey(name == ".ctor" ? "new" : name, arity));
            }
        }

        return names;
    }

    // Describes a type by its name and type arguments, which is all the match needs.
    private sealed class Shape : ISignatureTypeProvider<string, object?>
    {
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
            $"{genericType}<{string.Join(",", typeArguments.Select(argument => argument.Split('<')[0]))}>";

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            reader.GetString(reader.GetTypeDefinition(handle).Name);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
            reader.GetString(reader.GetTypeReference(handle).Name);

        public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle,
            byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, context);

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSZArrayType(string elementType) => elementType;
        public string GetArrayType(string elementType, ArrayShape shape) => elementType;
        public string GetByReferenceType(string elementType) => elementType;
        public string GetPointerType(string elementType) => elementType;
        public string GetPinnedType(string elementType) => elementType;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "";
        public string GetGenericMethodParameter(object? context, int index) => "";
        public string GetGenericTypeParameter(object? context, int index) => "";
    }
}
