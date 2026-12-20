using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace CompilerCompatibility.Tests;

// Phase 24: the local commands build, check, format and doc share one diagnostics format and one set of exit codes,
// while calls without a subcommand keep their legacy behaviour.
public class Phase24CommandTests
{
    private const string ValidProgram = "func main() -> none {\n    let x: i32 = 1;\n    return;\n}\n";
    private const string TypeMismatch = "func main() -> none {\n    let x: i32 = \"s\";\n    return;\n}\n";
    private const string AsyncWarning =
        "async func Work() -> System.Threading.Tasks.Task {\n    return;\n}\nfunc main() { }\n";

    [Fact]
    public void TopLevelVersion_PrintsTheVersionWithoutSources()
    {
        var result = Run("--version");

        Assert.Equal(0, result.ExitCode);
        Assert.Matches(@"^SocordiaC \d+\.\d+", result.Stdout.Trim());
    }

    [Fact]
    public void TopLevelHelp_PrintsCommands()
    {
        var result = Run("--help");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("build", result.Stdout);
        Assert.Contains("check", result.Stdout);
        Assert.Contains("format", result.Stdout);
        Assert.Contains("doc", result.Stdout);
    }

    [Theory]
    [InlineData("build")]
    [InlineData("check")]
    [InlineData("format")]
    [InlineData("doc")]
    public void CommandHelp_IsWrittenToStdoutAndExitsZero(string command)
    {
        var result = Run(command, "--help");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Usage", result.Stdout);
        Assert.True(string.IsNullOrEmpty(result.Stderr));
    }

    [Theory]
    [InlineData("build")]
    [InlineData("check")]
    public void MissingFiles_IsAnInvalidCallForBuildAndCheck(string command)
    {
        var result = Run(command);

        Assert.Equal(2, result.ExitCode);
    }

    [Fact]
    public void Doc_MissingOutput_IsAnInvalidCall()
    {
        var source = WriteSource(ValidProgram);

        var result = Run("doc", source);

        Assert.Equal(2, result.ExitCode);
    }

    [Fact]
    public void Format_UnknownOption_IsAnInvalidCall()
    {
        var result = Run("format", "--unknown");

        Assert.Equal(2, result.ExitCode);
    }

    [Fact]
    public void CheckJson_IsTheOnlyStdoutDocument_WithIdAndExclusiveEndPosition()
    {
        var source = WriteSource(AsyncWarning);

        var result = Run("check", source, "--error-format", "json");

        Assert.Equal(0, result.ExitCode);
        using var document = JsonDocument.Parse(result.Stdout);
        var diagnostic = document.RootElement.GetProperty("diagnostics").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "SOC024");

        Assert.Equal("warning", diagnostic.GetProperty("severity").GetString());
        Assert.Equal(source, diagnostic.GetProperty("file").GetString());
        Assert.True(diagnostic.GetProperty("line").GetInt32() >= 1);
        Assert.True(diagnostic.GetProperty("column").GetInt32() >= 1);
        Assert.True(diagnostic.GetProperty("endLine").GetInt32() >= diagnostic.GetProperty("line").GetInt32());
        Assert.True(diagnostic.GetProperty("endColumn").GetInt32() >= 1);
    }

    [Fact]
    public void BuildJson_WritesOnlyTheDocumentToStdout()
    {
        var directory = TempDirectory();
        var source = WriteSource(TypeMismatch, directory);
        var output = Path.Combine(directory, "main.dll");

        var result = Run("build", source, "--error-format", "json", "--output-path", output);

        Assert.Equal(1, result.ExitCode);
        using var document = JsonDocument.Parse(result.Stdout);
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Contains(document.RootElement.GetProperty("diagnostics").EnumerateArray(),
            diagnostic => diagnostic.GetProperty("text").GetString()!.Contains("Type mismatch", StringComparison.Ordinal));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Warnings_DoNotFailCheck_UnlessPromoted()
    {
        var source = WriteSource(AsyncWarning);

        var plain = Run("check", source);
        Assert.Equal(0, plain.ExitCode);
        Assert.Contains("SOC024", plain.Stderr);

        var warnedAsError = Run("check", source, "--warn-as-error", "SOC024");
        Assert.Equal(1, warnedAsError.ExitCode);

        var treatAll = Run("check", source, "--treat-warnings-as-errors");
        Assert.Equal(1, treatAll.ExitCode);

        var suppressed = Run("check", source, "--nowarn", "SOC024");
        Assert.Equal(0, suppressed.ExitCode);
        Assert.DoesNotContain("SOC024", suppressed.Stderr);
    }

    [Fact]
    public void CheckAndBuild_ReportTheSameError()
    {
        var directory = TempDirectory();
        var source = WriteSource(TypeMismatch, directory);
        var output = Path.Combine(directory, "main.dll");

        var check = Run("check", source, "--output-path", output);
        var build = Run("build", source, "--output-path", output);

        Assert.Equal(1, check.ExitCode);
        Assert.Equal(1, build.ExitCode);
        Assert.Contains("Type mismatch", check.Stderr);
        Assert.Contains("Type mismatch", build.Stderr);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Format_UsesTheEditorConfigOptions()
    {
        var directory = TempDirectory();
        WriteEditorConfig(directory, "indent_style = space\nindent_size = 2\n");
        var file = WriteSource("func main() -> none {\n        let x: i32 = 1;\n        return;\n}\n", directory);

        var result = Run("format", file);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("\n  let x: i32 = 1;", File.ReadAllText(file));
    }

    [Fact]
    public void DocXml_WritesOnlyDocumentation()
    {
        var directory = TempDirectory();
        var source = WriteSource("""
            /// <summary>Adds numbers.</summary>
            func Add(a: i32, b: i32): i32 {
                return a + b;
            }
            func main() { }
            """, directory);
        var xmlPath = Path.Combine(directory, "api.xml");
        var assemblyPath = Path.Combine(directory, "main.dll");

        var result = Run("doc", source, "--output", xmlPath, "--root-namespace", "DocCommand");

        Assert.Equal(0, result.ExitCode);
        Assert.True(File.Exists(xmlPath));
        Assert.False(File.Exists(assemblyPath));
        Assert.False(File.Exists(Path.ChangeExtension(assemblyPath, ".pdb")));
        var document = XDocument.Load(xmlPath);
        Assert.Contains(document.Descendants("member"),
            member => (string?)member.Attribute("name") == "M:DocCommand.Add(System.Int32,System.Int32)");
    }

    [Fact]
    public void DocHtml_WritesAnIndexAndPages()
    {
        var directory = TempDirectory();
        var source = WriteSource("""
            /// <summary>Adds numbers.</summary>
            func Add(a: i32, b: i32): i32 {
                return a + b;
            }
            """, directory);
        var outputDirectory = Path.Combine(directory, "docs");

        var result = Run("doc", source, "--format", "html", "--library", "--output", outputDirectory, "--root-namespace", "DocHtml");

        Assert.Equal(0, result.ExitCode);
        Assert.True(File.Exists(Path.Combine(outputDirectory, "index.html")));
        Assert.Contains(Directory.GetFiles(outputDirectory, "*.html"),
            page => Path.GetFileName(page) != "index.html" && File.ReadAllText(page).Contains("Adds numbers.", StringComparison.Ordinal));
    }

    [Fact]
    public void Doc_InvalidFormat_IsAnInvalidCall()
    {
        var source = WriteSource(ValidProgram);

        var result = Run("doc", source, "--format", "pdf", "--output", Path.Combine(TempDirectory(), "api"));

        Assert.Equal(2, result.ExitCode);
    }

    [Fact]
    public void Doc_WithErrors_WritesNoOutput()
    {
        var directory = TempDirectory();
        var source = WriteSource(TypeMismatch, directory);
        var xmlPath = Path.Combine(directory, "api.xml");

        var result = Run("doc", source, "--output", xmlPath);

        Assert.Equal(1, result.ExitCode);
        Assert.False(File.Exists(xmlPath));
    }

    private static string TempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "scc-phase24-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string WriteSource(string text, string? directory = null)
    {
        directory ??= TempDirectory();
        var path = Path.Combine(directory, "main.scs");
        File.WriteAllText(path, text);
        return path;
    }

    private static void WriteEditorConfig(string directory, string body)
    {
        File.WriteAllText(Path.Combine(directory, ".editorconfig"), "root = true\n\n[*.scs]\n" + body);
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
