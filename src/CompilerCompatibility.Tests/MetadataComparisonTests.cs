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

    // The C# reference declares a public class `Source` with `Fire`, an event and a delegate `Tick`. The Socordia version
    // of the same declarations must expose the same public types and methods, including the `BeginInvoke` and `EndInvoke`
    // that C# generates on every delegate.
    [Fact]
    public void SocordiaDeclarationsExposeTheSamePublicMembersAsTheCSharpReference()
    {
        var reference = PublicMembers(CSharpReference());
        var socordia = PublicMembers(CompileSocordiaReference());

        Assert.Equal(reference.OrderBy(m => m), socordia.OrderBy(m => m));
    }

    // The names alone do not prove the signatures agree, so the parameters of BeginInvoke and EndInvoke are compared too.
    [Fact]
    public void DelegateAsyncPairHasTheSameParametersAsTheCSharpReference()
    {
        var reference = ParametersOf(CSharpReference(), "Tick");
        var socordia = ParametersOf(CompileSocordiaReference(), "Tick");

        Assert.Equal(reference, socordia);
    }

    // The parameter names of `BeginInvoke` and `EndInvoke` on a delegate, in order, as `Method(name, name, …)` strings.
    private static IReadOnlyList<string> ParametersOf(string path, string delegateName)
    {
        using var file = new PEFile(path);
        var reader = file.Metadata;

        var type = reader.TypeDefinitions
            .Select(handle => reader.GetTypeDefinition(handle))
            .Single(definition => reader.GetString(definition.Name) == delegateName);

        return type.GetMethods()
            .Select(handle => reader.GetMethodDefinition(handle))
            .Where(method => reader.GetString(method.Name) is "BeginInvoke" or "EndInvoke")
            .OrderBy(method => reader.GetString(method.Name), StringComparer.Ordinal)
            .Select(method =>
                reader.GetString(method.Name) + "("
                + string.Join(", ", method.GetParameters()
                    .Select(parameter => reader.GetString(reader.GetParameter(parameter).Name))) + ")")
            .ToList();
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

    // The arithmetic of each method is the same in both compilers: the same operands are loaded and combined, whatever
    // local and branch code a Debug build wraps around it. Each method is checked on its own.
    [Theory]
    [InlineData("Add")]
    [InlineData("Sub")]
    [InlineData("Mul")]
    [InlineData("Identity")]
    public void ComputesTheSameOperationsAsTheCSharpReference(string method)
    {
        var reference = OpcodesOf(CSharpReference(), "Source", method);
        var socordia = OpcodesOf(CompileSocordiaReference(), "Source", method);

        Assert.NotEmpty(reference);
        Assert.NotEmpty(socordia);
        Assert.Equal(reference, socordia);
    }

    // The Socordia side of the same declarations, compiled as a library into a temporary file.
    private static string CompileSocordiaReference() =>
        CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference",
            "metadata-source.scs"), "CSharpSource");
}
