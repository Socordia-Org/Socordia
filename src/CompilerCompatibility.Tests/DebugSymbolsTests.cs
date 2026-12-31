using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace CompilerCompatibility.Tests;

public class DebugSymbolsTests
{
    private const string Source = """
        func add(a: i32, b: i32) -> i32 {
            return a + b;
        }

        func main() {
            let mut total = 0;
            for i in 1..3 {
                total = add(total, i);
            }
            let done = total;
        }
        """;

    [Fact]
    public void DebugBuild_WritesPdbWithSequencePointsAndSourceLocals()
    {
        var directory = Path.Combine(Path.GetTempPath(), "scc-debug-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "debug.scs");
        File.WriteAllText(sourcePath, Source);

        try
        {
            var output = CompilerRunner.CompileWith([sourcePath], "--debug-symbols", "--is-debug");
            var pdbPath = Path.ChangeExtension(output, ".pdb");
            Assert.True(File.Exists(pdbPath), "The debug build must write a PDB next to the assembly.");

            using var peStream = File.OpenRead(output);
            using var pe = new PEReader(peStream);
            var md = pe.GetMetadataReader();

            using var pdbStream = File.OpenRead(pdbPath);
            using var provider = MetadataReaderProvider.FromPortablePdbStream(pdbStream);
            var pdb = provider.GetMetadataReader();

            var document = pdb.GetDocument(pdb.Documents.Single());
            Assert.Equal(sourcePath, pdb.GetString(document.Name));

            var points = new List<SequencePoint>();
            foreach (var handle in md.MethodDefinitions)
            {
                var row = System.Reflection.Metadata.Ecma335.MetadataTokens.GetRowNumber(handle);
                var info = pdb.GetMethodDebugInformation(
                    System.Reflection.Metadata.Ecma335.MetadataTokens.MethodDebugInformationHandle(row));
                points.AddRange(info.GetSequencePoints());
            }

            var visibleLines = points.Where(point => !point.IsHidden).Select(point => point.StartLine).ToHashSet();
            Assert.Contains(2, visibleLines);
            Assert.Contains(6, visibleLines);
            Assert.Contains(7, visibleLines);
            Assert.Contains(8, visibleLines);
            Assert.Contains(10, visibleLines);

            var locals = Locals(pdb);
            Assert.Contains("total", locals);
            Assert.Contains("i", locals);
            Assert.Contains("done", locals);
            Assert.DoesNotContain(locals, name => name.Contains('<') || name.Contains('$'));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder must not fail the test.
            }
        }
    }

    [Fact]
    public void DebugBuild_KeepsThePdbIdReferencedByTheAssembly()
    {
        var directory = Path.Combine(Path.GetTempPath(), "scc-debug-id-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "debug.scs");
        File.WriteAllText(sourcePath, Source);

        try
        {
            var output = CompilerRunner.CompileWith([sourcePath], "--debug-symbols", "--is-debug");
            var pdbPath = Path.ChangeExtension(output, ".pdb");

            using var peStream = File.OpenRead(output);
            using var pe = new PEReader(peStream);
            var codeView = pe.ReadDebugDirectory()
                .Where(entry => entry.Type == DebugDirectoryEntryType.CodeView)
                .Select(entry => pe.ReadCodeViewDebugDirectoryData(entry))
                .Single();

            using var pdbStream = File.OpenRead(pdbPath);
            using var provider = MetadataReaderProvider.FromPortablePdbStream(pdbStream);
            var pdb = provider.GetMetadataReader();

            var id = pdb.DebugMetadataHeader.Id;
            var pdbGuid = new Guid(id.AsSpan(0, 16));
            Assert.Equal(pdbGuid, codeView.Guid);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder must not fail the test.
            }
        }
    }

    [Fact]
    public void DebugBuild_InlineIlMapsInstructionsAndFollowingCode()
    {
        var source = Path.Combine(Path.GetTempPath(), $"inline-il-pdb-{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            func adjust(a: i32) -> i32 {
                let mut value = a;
                il {
                    ldloc value
                    ldc.i4.2
                    add
                    stloc value
                }
                return value;
            }
            func main() { }
            """);

        try
        {
            var output = CompilerRunner.CompileWith([source], "--debug-symbols", "--is-debug");
            using var pe = new PEReader(File.OpenRead(output));
            var metadata = pe.GetMetadataReader();
            using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(output, ".pdb")));
            var pdb = provider.GetMetadataReader();
            var method = metadata.MethodDefinitions.Single(handle =>
                metadata.GetString(metadata.GetMethodDefinition(handle).Name) == "adjust");
            var body = pe.GetMethodBody(metadata.GetMethodDefinition(method).RelativeVirtualAddress).GetILBytes()!;
            var points = pdb.GetMethodDebugInformation(method).GetSequencePoints().Where(point => !point.IsHidden).ToArray();

            Assert.Equal(0x18, body[Assert.Single(points, point => point.StartLine == 5).Offset]);
            Assert.Equal(0x58, body[Assert.Single(points, point => point.StartLine == 6).Offset]);
            Assert.Contains(points, point => point.StartLine == 4);
            Assert.Contains(points, point => point.StartLine == 7);
            Assert.True(Assert.Single(points, point => point.StartLine == 9).Offset
                > Assert.Single(points, point => point.StartLine == 7).Offset);
        }
        finally
        {
            File.Delete(source);
        }
    }

    [Fact]
    public void DebugBuild_NestedBlockAndLambda_WriteNamedLocals()
    {
        var directory = Path.Combine(Path.GetTempPath(), "scc-debug-nested-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "nested.scs");
        File.WriteAllText(sourcePath, """
            import System;

            func nested(flag: bool) -> i32 {
                let outer = 1;
                if flag {
                    let inner = 2;
                    return outer + inner;
                }
                let f: Func<i32, i32> = (x: i32) => {
                    let inside = x + 1;
                    return inside;
                };
                return f(outer);
            }

            func main() {
                let result = nested(true);
            }
            """);

        try
        {
            var output = CompilerRunner.CompileWith([sourcePath], "--debug-symbols", "--is-debug");
            var pdbPath = Path.ChangeExtension(output, ".pdb");

            using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(pdbPath));
            var pdb = provider.GetMetadataReader();

            var locals = Locals(pdb);
            Assert.Contains("outer", locals);
            Assert.Contains("inner", locals);
            Assert.Contains("f", locals);
            Assert.Contains("inside", locals);
            Assert.Contains("result", locals);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder must not fail the test.
            }
        }
    }

    private const string IteratorSource = """
        import System.Collections.Generic;

        func values() -> IEnumerable<i32> {
            let mut first = true;
            try {
                yield return 1;
                yield return 2;
            }
            finally {
                let done = first;
            }
            yield break;
        }

        func main() {
            let seq = values();
        }
        """;

    [Fact]
    public void DebugBuild_IteratorWithTryFinally_HasSequencePointsAtYieldLines()
    {
        var directory = Path.Combine(Path.GetTempPath(), "scc-debug-iterator-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "iterator.scs");
        File.WriteAllText(sourcePath, IteratorSource);

        try
        {
            var output = CompilerRunner.CompileWith([sourcePath], "--debug-symbols", "--is-debug");
            var pdbPath = Path.ChangeExtension(output, ".pdb");

            using var peStream = File.OpenRead(output);
            using var pe = new PEReader(peStream);
            var md = pe.GetMetadataReader();

            using var pdbStream = File.OpenRead(pdbPath);
            using var provider = MetadataReaderProvider.FromPortablePdbStream(pdbStream);
            var pdb = provider.GetMetadataReader();

            var points = new List<SequencePoint>();
            foreach (var handle in md.MethodDefinitions)
            {
                var row = System.Reflection.Metadata.Ecma335.MetadataTokens.GetRowNumber(handle);
                var info = pdb.GetMethodDebugInformation(
                    System.Reflection.Metadata.Ecma335.MetadataTokens.MethodDebugInformationHandle(row));
                points.AddRange(info.GetSequencePoints());
            }

            var visibleLines = points.Where(point => !point.IsHidden).Select(point => point.StartLine).ToHashSet();
            Assert.Contains(4, visibleLines);
            Assert.Contains(6, visibleLines);
            Assert.Contains(7, visibleLines);
            Assert.Contains(10, visibleLines);
            Assert.Contains(12, visibleLines);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder must not fail the test.
            }
        }
    }

    private static List<string> Locals(MetadataReader pdb)
    {
        var names = new List<string>();
        foreach (var handle in pdb.LocalScopes)
        {
            var scope = pdb.GetLocalScope(handle);
            foreach (var variableHandle in scope.GetLocalVariables())
                names.Add(pdb.GetString(pdb.GetLocalVariable(variableHandle).Name));
        }

        return names;
    }
}
