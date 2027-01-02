using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace CompilerCompatibility.Tests;

// `scc check` validates the sources and writes nothing; `scc build` and the call without a subcommand keep writing.
public class CheckCommandTests
{
    private const string TypeMismatch = "func main() -> none {\n    let x: i32 = \"s\";\n    return;\n}\n";

    [Fact]
    public void Check_ReportsErrorsWithExitCode1_AndWritesNoAssembly()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, TypeMismatch);

        var result = Run("check", source, "--output-path", output);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Type mismatch", result.Stderr);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Check_TextDiagnostics_ShowLocationSourceAndCaret()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, TypeMismatch);

        var result = Run("check", source, "--output-path", output);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains($"{source}:2:", result.Stderr);
        Assert.Contains("let x: i32 = \"s\";", result.Stderr);
        Assert.Contains("^", result.Stderr);
        Assert.Contains("error: Type mismatch", result.Stderr);
        Assert.DoesNotContain("\\u001b[", result.Stderr);
    }

    [Fact]
    public void Check_JsonFormat_RemainsMachineReadableWithoutSourceSnippet()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, TypeMismatch);

        var result = Run("check", source, "--error-format", "json", "--output-path", output);

        Assert.Equal(1, result.ExitCode);
        using var document = JsonDocument.Parse(result.Stdout);
        Assert.DoesNotContain("^", result.Stdout);
        Assert.DoesNotContain("let x: i32", result.Stdout);
        Assert.Equal("error", document.RootElement.GetProperty("diagnostics").EnumerateArray()
            .Single(diagnostic => diagnostic.GetProperty("severity").GetString() == "error")
            .GetProperty("severity").GetString());
    }

    [Fact]
    public void Check_ValidSource_ExitsZeroAndWritesNoAssembly()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, "func main() -> none {\n    let x: i32 = 1;\n    return;\n}\n");

        var result = Run("check", source, "--output-path", output);

        Assert.Equal(0, result.ExitCode);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Check_JsonFormat_WritesOneDocumentWithSchemaVersion()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, TypeMismatch);

        var result = Run("check", source, "--error-format", "json", "--output-path", output);

        Assert.Equal(1, result.ExitCode);
        using var document = JsonDocument.Parse(result.Stdout);
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());

        var error = document.RootElement.GetProperty("diagnostics").EnumerateArray()
            .Single(diagnostic => diagnostic.GetProperty("severity").GetString() == "error");
        Assert.Contains("Type mismatch", error.GetProperty("text").GetString());
    }

    [Fact]
    public void Check_UnknownErrorFormat_IsAnInvalidCall()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, TypeMismatch);

        var result = Run("check", source, "--error-format", "yaml", "--output-path", output);

        Assert.Equal(2, result.ExitCode);
    }

    [Fact]
    public void Build_WithAndWithoutSubcommand_BothWriteTheAssembly()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, "func main() -> none {\n    let x: i32 = 1;\n    return;\n}\n");

        var plain = Run(source, "--output-path", output);
        Assert.Equal(0, plain.ExitCode);
        Assert.True(File.Exists(output));
        File.Delete(output);

        var subcommand = Run("build", source, "--output-path", output);
        Assert.Equal(0, subcommand.ExitCode);
        Assert.True(File.Exists(output));
    }

    [Fact]
    public void PrintAst_ShowsEachParsedTreeInSourceOrder_WithoutWritingFiles()
    {
        var (source, output) = Paths();
        var second = Path.ChangeExtension(source, "other.scs");
        File.WriteAllText(source, "func main() { let answer = 6 + 7; }");
        File.WriteAllText(second, "func extra() { }");

        var result = Run("build", source, second, "--print-ast", "--documentation", "--emit-ref", "--output-path", output);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("RootBlock", result.Stdout);
        Assert.Contains("FunctionDefinition", result.Stdout);
        Assert.Contains("Name=\"answer\"", result.Stdout);
        Assert.Contains("Operator=\"+\"", result.Stdout);
        Assert.Contains("Value=7", result.Stdout);
        Assert.Contains(source, result.Stdout);
        Assert.Contains(second, result.Stdout);
        Assert.True(result.Stdout.IndexOf(source, StringComparison.Ordinal) < result.Stdout.IndexOf(second, StringComparison.Ordinal));
        Assert.False(File.Exists(output));
        Assert.False(File.Exists(Path.ChangeExtension(output, "ref.dll")));
        Assert.False(File.Exists(Path.ChangeExtension(output, "xml")));
    }

    [Fact]
    public void PrintIr_MatchesEmitIr_AndCanFollowTheAst()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, "func add(x: i32) -> i32 { return x + 1; }");

        var original = Run(source, "--emit-ir", "--output-path", output);
        var alias = Run(source, "--print-ir", "--output-path", output);
        var both = Run(source, "--print-ast", "--print-ir", "--output-path", output);

        Assert.Equal(0, original.ExitCode);
        Assert.Equal(0, alias.ExitCode);
        Assert.Equal(0, both.ExitCode);
        Assert.Contains("Globals::add", original.Stdout);
        Assert.Equal(original.Stdout, alias.Stdout);
        Assert.Contains("FunctionDefinition", both.Stdout);
        Assert.EndsWith(original.Stdout, both.Stdout);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void DebugOutput_LeavesJsonOnStdout_AndKeepsCompilationErrors()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, TypeMismatch);

        var result = Run("check", source, "--is-debug", "--print-ast", "--print-ir", "--error-format", "json", "--output-path", output);

        Assert.Equal(1, result.ExitCode);
        using var document = JsonDocument.Parse(result.Stdout);
        Assert.Contains("Type mismatch", document.RootElement.GetProperty("diagnostics").GetRawText());
        Assert.Contains("FunctionDefinition", result.Stderr);
        Assert.DoesNotContain("Globals::main", result.Stderr);
        Assert.Contains("Compiler metrics:", result.Stderr);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Metrics_RequireDebugMode_NotJustDebugSymbols()
    {
        var (source, output) = Paths();
        File.WriteAllText(source, "func main() { }");

        var normal = Run("check", source, "--debug-symbols", "--output-path", output);
        var debug = Run("check", source, "--is-debug", "--output-path", output);

        Assert.Equal(0, normal.ExitCode);
        Assert.Equal(0, debug.ExitCode);
        Assert.DoesNotContain("Compiler metrics:", normal.Stderr);
        Assert.DoesNotContain("Compiler metrics:", debug.Stdout);
        Assert.Contains("Compiler metrics:", debug.Stderr);
        Assert.Contains("parse=", debug.Stderr);
        Assert.Contains("compile=", debug.Stderr);
        Assert.Matches(@"total=\d+\.\d+ ms", debug.Stderr);
    }

    private static (string Source, string Output) Paths()
    {
        var directory = Path.Combine(Path.GetTempPath(), "scc-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return (Path.Combine(directory, "main.scs"), Path.Combine(directory, "main.dll"));
    }

    private static (int ExitCode, string Stdout, string Stderr) Run(params string[] arguments)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add(CompilerRunner.CompilerDll);
        foreach (var argument in arguments)
        {
            psi.ArgumentList.Add(argument);
        }

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, stdout.Result, stderr);
    }
}
