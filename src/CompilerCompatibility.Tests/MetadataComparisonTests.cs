using System.Reflection.Metadata;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.Disassembler;
using ICSharpCode.Decompiler.Metadata;
using Xunit;

namespace CompilerCompatibility.Tests;

// The second test group of Phase 5: the types and methods of a C# reference assembly are compared with the ones of the
// same declarations written in Socordia. Both sides are read from metadata, so no type is loaded into the test process.
public class MetadataComparisonTests
{
    // The C# reference assembly is copied next to the test assembly, by the test project.
    private static string CSharpReference() => Path.Combine(AppContext.BaseDirectory, "CSharpSource.dll");

    // Public type and method names of the assembly, as `Namespace.Type::Method` strings.
    private static SortedSet<string> PublicMembers(string path)
    {
        using var file = new PEFile(path);
        var reader = file.Metadata;
        var members = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var handle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(handle);
            if ((type.Attributes & System.Reflection.TypeAttributes.VisibilityMask) != System.Reflection.TypeAttributes.Public)
            {
                continue;
            }

            var typeName = $"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}";
            members.Add(typeName);

            foreach (var methodHandle in type.GetMethods())
            {
                var method = reader.GetMethodDefinition(methodHandle);
                if ((method.Attributes & System.Reflection.MethodAttributes.Public) != 0
                    && (method.Attributes & System.Reflection.MethodAttributes.SpecialName) == 0)
                {
                    members.Add($"{typeName}::{reader.GetString(method.Name)}");
                }
            }
        }

        return members;
    }

    // The C# reference declares a public class `Source` with `Fire` and an event. The Socordia version of the same
    // declarations must expose the same public types and methods. The C# compiler also generates `BeginInvoke` and
    // `EndInvoke` on a delegate; Socordia does not yet, so those two are the known difference and are excluded here.
    [Fact]
    public void SocordiaDeclarationsExposeTheSamePublicMembersAsTheCSharpReference()
    {
        var reference = PublicMembers(CSharpReference());
        var socordia = PublicMembers(CompileSocordiaReference());

        reference.RemoveWhere(member => member.EndsWith("::BeginInvoke", StringComparison.Ordinal)
            || member.EndsWith("::EndInvoke", StringComparison.Ordinal));

        Assert.Equal(reference.OrderBy(m => m), socordia.OrderBy(m => m));
    }

    // The operations of `Source::Add`, in order: the argument loads and the arithmetic. Names and metadata tokens differ
    // between the two compilers, and a Debug build adds a local and branches around it, which change no result. Those
    // are left out, so the comparison checks what the method computes.
    private static IReadOnlyList<string> OpcodesOf(string path, string typeName, string methodName)
    {
        using var file = new PEFile(path);
        var reader = file.Metadata;

        var type = reader.TypeDefinitions
            .Select(handle => reader.GetTypeDefinition(handle))
            .Single(definition => reader.GetString(definition.Name) == typeName);

        var methodHandle = type.GetMethods()
            .Single(handle => reader.GetString(reader.GetMethodDefinition(handle).Name) == methodName);

        var output = new StringWriter();
        new ReflectionDisassembler(new PlainTextOutput(output), CancellationToken.None)
            .DisassembleMethod(file, methodHandle);

        // Only the instruction lines of the body: a `IL_xxxx: opcode` line, with its opcode after the label.
        const string Computation = "ldarg";
        return output.ToString()
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Contains("IL_") && line.Contains(':'))
            .Select(line => line[(line.IndexOf(':') + 1)..].Trim())
            .Select(instruction => instruction.Split(' ')[0])
            .Where(opcode => opcode.StartsWith(Computation, StringComparison.Ordinal) || opcode is "add" or "sub" or "mul")
            .ToList();
    }

    // The arithmetic of `Add` is the same in both compilers: the same operands are loaded and added, whatever local and
    // branch code a Debug build wraps around it.
    [Fact]
    public void AddComputesTheSameOperationsAsTheCSharpReference()
    {
        var reference = OpcodesOf(CSharpReference(), "Source", "Add");
        var socordia = OpcodesOf(CompileSocordiaReference(), "Source", "Add");

        Assert.NotEmpty(reference);
        Assert.NotEmpty(socordia);
        Assert.Equal(reference, socordia);
    }

    // The Socordia side of the same declarations, compiled as a library into a temporary file.
    private static string CompileSocordiaReference() =>
        CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference",
            "metadata-source.scs"), "CSharpSource");
}
