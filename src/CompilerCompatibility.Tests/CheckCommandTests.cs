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
