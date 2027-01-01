using System.Diagnostics;
using Xunit;

namespace CompilerCompatibility.Tests;

// The compiler emits calls into Socordia.Runtime, for example for events, so a project built with the SDK gets the
// runtime without referencing it itself.
public class SdkImplicitReferenceTests
{
    [Fact]
    public async Task ProjectWithoutReferences_UsesTheRuntimeAndTheBaseLibrary()
    {
        var srcRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var configuration = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent!.Name;
        var package = Directory
            .GetFiles(Path.Combine(srcRoot, "Socordia.Build.Tasks", "bin", configuration), "Socordia.Sdk.*.nupkg")
            .Where(file => !file.EndsWith(".symbols.nupkg", StringComparison.Ordinal))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .First();
        var version = Path.GetFileNameWithoutExtension(package)["Socordia.Sdk.".Length..];

        var root = Path.Combine(Path.GetTempPath(), $"implicitref_{Guid.NewGuid():N}");
        var app = Path.Combine(root, "app");
        var feed = Path.Combine(root, "feed");
        var packages = Path.Combine(root, "packages");
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(feed);
        File.Copy(package, Path.Combine(feed, Path.GetFileName(package)));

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
            </Project>
            """);
        File.WriteAllText(Path.Combine(app, "program.scs"), """
            module App;

            public struct Point includes Equality
            {
                let X: i32;

                constructor(x: i32) { X = x; }
            }

            public delegate Changed(value: i32) -> none;

            public class Counter
            {
                public event OnChange: Changed;

                public func Set(value: i32)
                {
                    raise OnChange(value);
                }
            }

            func show(value: i32) { System.Console::WriteLine("received {0}", value); }

            func main()
            {
                let weight: Measurement = Measurement::Parse("11 kg");
                System.Console::WriteLine("weight {0}", weight);
                let counter = Counter::new();
                counter.OnChange += show;
                counter.Set(42);

                let name: Socordia.Base.Values.Trimmed = "  Anna  ";
                System.Console::WriteLine("name [{0}]", name as string);
                System.Console::WriteLine("equal {0}", Point::new(1) == Point::new(1));
            }
            """);

        try
        {
            var run = await RunAsync(app, packages, "dotnet", "run", "--nologo", "--project", "Demo.scsproj");

            Assert.True(run.ExitCode == 0, run.Output);
            Assert.Contains("weight 11 kg", run.Output);
            Assert.Contains("received 42", run.Output);
            Assert.Contains("name [Anna]", run.Output);
            Assert.Contains("equal True", run.Output);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(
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
        // A build server would keep the temporary package folder of this test locked.
        psi.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdout + await stderr);
    }
}
