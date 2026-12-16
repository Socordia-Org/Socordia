using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Cilica.AsmIO;
using Cilica.IR;

namespace SocordiaC.Compilation;

// Cilica writes sequence points but no local variables into the Portable PDB. netcoredbg derives the Locals scope
// from LocalScope/LocalVariable rows, so this step rebuilds the PDB with those rows added for source-named locals.
public static class PortablePdbLocals
{
    public static void Extend(Driver driver, string assemblyPath)
    {
        var pdbPath = Path.ChangeExtension(assemblyPath, ".pdb");
        if (!File.Exists(assemblyPath) || !File.Exists(pdbPath))
            return;

        var pdbBytes = File.ReadAllBytes(pdbPath);
        using var originalStream = new MemoryStream(pdbBytes);
        using var originalProvider = MetadataReaderProvider.FromPortablePdbStream(originalStream);
        var original = originalProvider.GetMetadataReader();

        using var peStream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(peStream);
        var md = pe.GetMetadataReader();

        var builder = new MetadataBuilder();
        var documents = CopyDocuments(original, builder);

        var methodRowCount = md.GetTableRowCount(TableIndex.MethodDef);
        for (var row = 1; row <= methodRowCount; row++)
        {
            var debugRow = row <= original.MethodDebugInformation.Count
                ? original.GetMethodDebugInformation(MetadataTokens.MethodDebugInformationHandle(row))
                : default;

            var document = default(DocumentHandle);
            if (!debugRow.Document.IsNil && documents.TryGetValue(MetadataTokens.GetRowNumber(debugRow.Document), out var mapped))
                document = mapped;

            var points = default(BlobHandle);
            if (!debugRow.SequencePointsBlob.IsNil)
            {
                var bytes = original.GetBlobBytes(debugRow.SequencePointsBlob);
                var signatureRow = LocalSignatureRow(pe, md, MetadataTokens.MethodDefinitionHandle(row));
                points = signatureRow == 0
                    ? builder.GetOrAddBlob(bytes)
                    : builder.GetOrAddBlob(ReplaceLocalSignature(bytes, signatureRow));
            }

            builder.AddMethodDebugInformation(document, points);
        }

        AddLocals(driver, builder);

        var typeSystemRows = ImmutableArray.CreateBuilder<int>(MetadataTokens.TableCount);
        for (var table = 0; table < MetadataTokens.TableCount; table++)
            typeSystemRows.Add(md.GetTableRowCount((TableIndex)table));

        var entryPoint = original.DebugMetadataHeader.EntryPoint;
        var idBytes = original.DebugMetadataHeader.Id;
        var contentId = new BlobContentId(new Guid(idBytes.AsSpan(0, 16)), BitConverter.ToUInt32(idBytes.AsSpan(16, 4)));
        var pdbBuilder = new PortablePdbBuilder(builder, typeSystemRows.MoveToImmutable(), entryPoint,
            _ => contentId);

        var output = new BlobBuilder();
        pdbBuilder.Serialize(output);
        using var file = File.Create(pdbPath);
        output.WriteContentTo(file);
    }

    private static Dictionary<int, DocumentHandle> CopyDocuments(MetadataReader original, MetadataBuilder builder)
    {
        var map = new Dictionary<int, DocumentHandle>();
        foreach (var handle in original.Documents)
        {
            var document = original.GetDocument(handle);
            var name = original.GetString(document.Name);
            var hash = document.Hash.IsNil ? [] : original.GetBlobBytes(document.Hash);
            var language = original.GetGuid(document.Language);
            var hashAlgorithm = original.GetGuid(document.HashAlgorithm);

            var added = builder.AddDocument(
                builder.GetOrAddDocumentName(name),
                hashAlgorithm == Guid.Empty ? default : builder.GetOrAddGuid(hashAlgorithm),
                hash.Length == 0 ? default : builder.GetOrAddBlob(hash),
                language == Guid.Empty ? default : builder.GetOrAddGuid(language));

            map[MetadataTokens.GetRowNumber(handle)] = added;
        }

        return map;
    }

    // The local variable signature row of the method body, or 0 when it has none.
    private static int LocalSignatureRow(PEReader pe, MetadataReader md, MethodDefinitionHandle handle)
    {
        var definition = md.GetMethodDefinition(handle);
        if (definition.RelativeVirtualAddress == 0)
            return 0;

        try
        {
            var body = pe.GetMethodBody(definition.RelativeVirtualAddress);
            return body.LocalSignature.IsNil ? 0 : MetadataTokens.GetRowNumber(body.LocalSignature);
        }
        catch (BadImageFormatException)
        {
            return 0;
        }
    }

    // The sequence points blob starts with the local signature row; Cilica writes 0 there, so the row is replaced.
    private static byte[] ReplaceLocalSignature(byte[] bytes, int signatureRow)
    {
        var headerLength = CompressedHeaderLength(bytes[0]);
        var result = new BlobBuilder();
        result.WriteCompressedInteger(signatureRow);
        result.WriteBytes(bytes, headerLength, bytes.Length - headerLength);
        return result.ToArray();
    }

    private static int CompressedHeaderLength(byte first)
    {
        if (first < 0x80)
            return 1;
        if ((first & 0xC0) == 0x80)
            return 2;
        if ((first & 0xE0) == 0xC0)
            return 4;

        return 1;
    }

    private static void AddLocals(Driver driver, MetadataBuilder builder)
    {
        var methods = driver.Compilation.Module.MethodDefs().ToList();
        for (var i = 0; i < methods.Count; i++)
        {
            var entries = SourceLocals(methods[i]);
            if (entries.Count == 0)
                continue;

            var first = default(LocalVariableHandle);
            foreach (var (index, name) in entries)
            {
                var variable = builder.AddLocalVariable(LocalVariableAttributes.None, index,
                    builder.GetOrAddString(name));
                if (first.IsNil)
                    first = variable;
            }

            var codeSize = methods[i].ILBody?.GetCodeSize() ?? 0;
            builder.AddLocalScope(MetadataTokens.MethodDefinitionHandle(i + 1), default, first, default, 0,
                codeSize);
        }
    }

    // Cilica sorts IL locals by use count, so the signature index is not the declaration order. The slot objects
    // still carry the source name and their IR use count; matching by use count and type recovers the index.
    private static List<(int Index, string Name)> SourceLocals(MethodDef method)
    {
        var body = method.Body;
        if (body is null || method.ILBody is not { } il || il.Locals.Length == 0)
            return [];

        var slots = body.LocalVars().Where(slot => slot.NumUses > 0)
            .OrderByDescending(slot => slot.NumUses)
            .ToList();
        if (slots.Count == 0)
            return [];

        var names = body.GetSymbolTable();
        var used = new bool[slots.Count];
        var result = new List<(int Index, string Name)>();

        foreach (var local in il.Locals)
        {
            var slotIndex = -1;
            for (var s = 0; s < slots.Count; s++)
            {
                if (used[s] || !SameType(slots[s].Type, local.Type))
                    continue;

                slotIndex = s;
                break;
            }

            if (slotIndex < 0)
            {
                for (var s = 0; s < slots.Count; s++)
                {
                    if (used[s])
                        continue;

                    slotIndex = s;
                    break;
                }
            }

            if (slotIndex < 0)
                break;

            used[slotIndex] = true;
            var name = names.GetName(slots[slotIndex]);
            if (!IsSourceName(name))
                continue;

            result.Add((local.Index, name!));
        }

        return result;
    }

    private static bool SameType(TypeDesc left, TypeDesc right) =>
        string.Equals(left.ToString(), right.ToString(), StringComparison.Ordinal);

    private static bool IsSourceName(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        if (!char.IsLetter(name[0]) && name[0] != '_')
            return false;

        return name.All(c => char.IsLetterOrDigit(c) || c == '_');
    }
}
