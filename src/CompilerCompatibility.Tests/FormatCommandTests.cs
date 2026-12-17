using System.Diagnostics;
using Xunit;

namespace CompilerCompatibility.Tests;

// `scc format` rewrites only the files whose text changes, `--check` names them without writing, and a file with syntax
// errors is never overwritten.
public class FormatCommandTests
{
    private const string Unformatted = "func main() -> none {\n     let x: i32 = 1;\n return;\n}\n";
    private const string Broken = "func main() -> none {\n    let x: i32 = ;\n}\n";

    [Fact]
    public void Format_RewritesAFileThatNeedsFormatting()
    {
        var file = WriteTemp(Unformatted);

        var result = Run("format", file);

        Assert.Equal(0, result.ExitCode);
        Assert.NotEqual(Unformatted, File.ReadAllText(file));
    }

    [Fact]
    public void Format_Check_ReportsTheFileAndWritesNothing()
    {
        var file = WriteTemp(Unformatted);

        var result = Run("format", "--check", file);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(file, result.Stdout);
        Assert.Equal(Unformatted, File.ReadAllText(file));
    }

    [Fact]
    public void Format_AlreadyFormattedFile_IsLeftAlone()
    {
        var file = WriteTemp(Unformatted);
        Run("format", file);
        var formatted = File.ReadAllText(file);

        var result = Run("format", file);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(formatted, File.ReadAllText(file));
    }

    [Fact]
    public void Format_FileWithSyntaxErrors_IsNeverOverwritten()
    {
        var file = WriteTemp(Broken);

        var result = Run("format", file);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("syntax errors", result.Stderr);
        Assert.Equal(Broken, File.ReadAllText(file));
    }

    private static string WriteTemp(string text)
    {
        var directory = Path.Combine(Path.GetTempPath(), "scc-format-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "main.scs");
        File.WriteAllText(file, text);
        return file;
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
