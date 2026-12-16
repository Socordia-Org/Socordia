using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace CompilerCompatibility.Tests;

// The language service in Visual Studio gets the compiler arguments from CompileDesignTime without running a build.
public class DesignTimeBuildTests
{
    [Fact]
    public async Task CompileDesignTime_ReturnsCompilerArgumentsWithoutCompiling()
    {
        var srcRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var configuration = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent!.Name;
        var package = Directory
            .GetFiles(Path.Combine(srcRoot, "Socordia.Build.Tasks", "bin", configuration), "Socordia.Sdk.*.nupkg")
            .Where(file => !file.EndsWith(".symbols.nupkg", StringComparison.Ordinal))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .First();
        var version = Path.GetFileNameWithoutExtension(package)["Socordia.Sdk.".Length..];

        var root = Path.Combine(Path.GetTempPath(), $"designtime_{Guid.NewGuid():N}");
        var app = Path.Combine(root, "app");
        var feed = Path.Combine(root, "feed");
        var packages = Path.Combine(root, "packages");
        Directory.CreateDirectory(Path.Combine(app, "lib"));
        Directory.CreateDirectory(Path.Combine(app, "analyzers"));
        Directory.CreateDirectory(feed);
        File.Copy(package, Path.Combine(feed, Path.GetFileName(package)));

        var referencedAssembly = typeof(Socordia.Build.Tasks.SocordiaBuildTask).Assembly.Location;
        File.Copy(referencedAssembly, Path.Combine(app, "lib", Path.GetFileName(referencedAssembly)));

        File.WriteAllText(Path.Combine(root, "NuGet.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="{feed}" />
              </packageSources>
            </configuration>
            """);

        File.WriteAllText(Path.Combine(app, "Demo.scsproj"), $"""
            <Project Sdk="Socordia.Sdk/{version}">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="Socordia.Build.Tasks">
                  <HintPath>lib/{Path.GetFileName(referencedAssembly)}</HintPath>
                </Reference>
                <SocordiaAnalyzer Include="analyzers/MyAnalyzer.dll" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(app, "program.scs"), "func main() { }");

        try
        {
            var restore = await RunAsync(app, packages, "dotnet", "restore", "--nologo", "-v:q");
            Assert.True(restore.ExitCode == 0, restore.Output);

            var build = await RunAsync(app, packages, "dotnet", "msbuild", "Demo.scsproj", "-nologo",
                "-t:CompileDesignTime", "-p:DesignTimeBuild=true", "-getItem:_CompilerCommandLineArgs");
            Assert.True(build.ExitCode == 0, build.Output);

            using var json = JsonDocument.Parse(build.StandardOutput);
            var args = json.RootElement.GetProperty("Items").GetProperty("_CompilerCommandLineArgs")
                .EnumerateArray()
                .Select(item => item.GetProperty("Identity").GetString()!)
                .ToList();

            Assert.Contains(Path.Combine(app, "program.scs"), args);
            Assert.Contains("--output-type=Exe", args);
            Assert.Contains(args, arg => arg.StartsWith("--output-path=", StringComparison.Ordinal)
                && arg.EndsWith("Demo.dll", StringComparison.Ordinal)
                && Path.IsPathFullyQualified(arg["--output-path=".Length..]));
            Assert.Contains("--root-namespace=Demo", args);
            Assert.Contains("--target-framework=net11.0", args);
            Assert.Contains(args, arg => arg.StartsWith("--version=", StringComparison.Ordinal));
            Assert.Contains("--olevel=O0", args);
            Assert.Contains("--is-debug", args);
            Assert.Contains("--debug-symbols", args);
            Assert.Contains(args, arg => arg == $"--reference={Path.Combine(app, "lib", Path.GetFileName(referencedAssembly))}");
            Assert.Contains(args, arg => arg == $"--analyzer={Path.Combine(app, "analyzers", "MyAnalyzer.dll")}");
            Assert.DoesNotContain(args, arg => arg.Replace('\\', '/').Contains("/packs/Microsoft.NETCore.App.Ref/", StringComparison.Ordinal));

            // CompileDesignTime only returns the arguments; it must not run the compiler.
            Assert.False(File.Exists(Path.Combine(app, "bin", "Debug", "net11.0", "Demo.dll")));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    private static async Task<(int ExitCode, string Output, string StandardOutput)> RunAsync(
        string workingDirectory, string nugetPackages, string fileName, params string[] arguments)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            psi.ArgumentList.Add(argument);
        }
        psi.Environment["NUGET_PACKAGES"] = nugetPackages;

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await stdout + await stderr;
        return (process.ExitCode, output, await stdout);
    }
}
