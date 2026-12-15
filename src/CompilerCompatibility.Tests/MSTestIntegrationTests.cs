using System.Diagnostics;
using Xunit;

namespace CompilerCompatibility.Tests;

// A Socordia assembly that uses MSTest's attributes and Assert is discovered and executed by the real MSTest adapter
// through VSTest, the same way `dotnet test` runs a test project.
public class MSTestIntegrationTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"mstest_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    // Compiles the source as a library and prepares a folder VSTest can run: the assembly's file name matches its
    // assembly name, it carries a runtimeconfig, and the testhost and MSTest adapter files sit next to it.
    private static string PrepareAssembly(params string[] sources)
    {
        var assemblyName = $"MSTestOut{Guid.NewGuid():N}";
        var framework = Path.Combine(AppContext.BaseDirectory, "MSTest.TestFramework.dll");
        var compiled = CompilerRunner.CompileWith([.. sources], "--output-type", "Library",
            "--root-namespace", assemblyName, "--reference", framework);

        var directory = Path.Combine(Path.GetTempPath(), $"mstest_run_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        var assembly = Path.Combine(directory, assemblyName + ".dll");
        File.Copy(compiled, assembly);
        File.Delete(compiled);

        File.WriteAllText(Path.Combine(directory, assemblyName + ".runtimeconfig.json"), """
            {
              "runtimeOptions": {
                "tfm": "net11.0",
                "framework": {
                  "name": "Microsoft.NETCore.App",
                  "version": "11.0.0"
                }
              }
            }
            """);

        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.*", SearchOption.TopDirectoryOnly))
        {
            var extension = Path.GetExtension(file);
            if (extension is not ".dll" and not ".exe")
                continue;

            var target = Path.Combine(directory, Path.GetFileName(file));
            if (!File.Exists(target))
                File.Copy(file, target);
        }

        return assembly;
    }

    private static (int ExitCode, string Output) VSTest(string assembly, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        startInfo.ArgumentList.Add("vstest");
        startInfo.ArgumentList.Add(assembly);
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();

        return (process.ExitCode, stdout.Result + stderr.Result);
    }

    [Fact]
    public void SocordiaTestAssembly_IsDiscoveredAndRunByMSTest()
    {
        var definition = Source("""
            import Microsoft.VisualStudio.TestTools.UnitTesting;

            @TestClass
            public class MathTests
            {
            }
            """);

        var implementation = Source("""
            import Microsoft.VisualStudio.TestTools.UnitTesting;

            implement MathTests
            {
                @TestMethod
                func Adds()
                {
                    Assert::AreEqual(4, 2 + 2);
                }

                @TestMethod
                func Fails()
                {
                    Assert::AreEqual(5, 2 + 2);
                }
            }
            """);

        var assembly = PrepareAssembly(definition, implementation);
        var directory = Path.GetDirectoryName(assembly)!;

        try
        {
            var listed = VSTest(assembly, "--ListTests");

            Assert.Contains("Adds", listed.Output);
            Assert.Contains("Fails", listed.Output);

            var passed = VSTest(assembly, "--TestCaseFilter:FullyQualifiedName~MathTests.Adds");
            Assert.True(passed.ExitCode == 0, passed.Output);

            var failed = VSTest(assembly, "--TestCaseFilter:FullyQualifiedName~MathTests.Fails");
            Assert.NotEqual(0, failed.ExitCode);
            Assert.Contains("Assertion failed", failed.Output);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A file held briefly by the testhost must not hide the assertion result.
            }
        }
    }

    [Fact]
    public void ExampleTestProject_IsDiscoveredAndRunByMSTest()
    {
        var sampleDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "MSTestSample"));
        var assembly = PrepareAssembly(Path.Combine(sampleDirectory, "MathTests.scs"),
            Path.Combine(sampleDirectory, "MathTests.implementation.scs"));
        var directory = Path.GetDirectoryName(assembly)!;

        try
        {
            var listed = VSTest(assembly, "--ListTests");
            Assert.Contains("Adds", listed.Output);
            Assert.Contains("Multiplies", listed.Output);

            var run = VSTest(assembly);
            Assert.True(run.ExitCode == 0, run.Output);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A file held briefly by the testhost must not hide the assertion result.
            }
        }
    }
}
