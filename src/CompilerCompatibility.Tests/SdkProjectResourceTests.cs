using System.Diagnostics;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A .scsproj uses the same resource pipeline as the C# SDK: the manifest name comes from the
// root namespace and the project path, LogicalName overrides it, and .resx files are compiled.
public class SdkProjectResourceTests
{
    [Fact]
    public async Task ProjectResources_AreNamedCompiledAndPlacedLikeTheCSharpSdk()
    {
        var srcRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var configuration = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent!.Name;
        var package = Directory
            .GetFiles(Path.Combine(srcRoot, "Socordia.Build.Tasks", "bin", configuration), "Socordia.Sdk.*.nupkg")
            .Where(file => !file.EndsWith(".symbols.nupkg", StringComparison.Ordinal))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .First();
        var version = Path.GetFileNameWithoutExtension(package)["Socordia.Sdk.".Length..];

        var root = Path.Combine(Path.GetTempPath(), $"sdkres_{Guid.NewGuid():N}");
        var app = Path.Combine(root, "app");
        var feed = Path.Combine(root, "feed");
        Directory.CreateDirectory(Path.Combine(app, "sub"));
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

        var project = $"ResProj{Guid.NewGuid():N}";
        File.WriteAllText(Path.Combine(app, project + ".scsproj"), $"""
            <Project Sdk="Socordia.Sdk/{version}">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <EmbeddedResource Include="data.txt" />
                <EmbeddedResource Include="sub/nested.txt" LogicalName="Custom.Nested" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(app, "data.txt"), "hello-resource");
        File.WriteAllText(Path.Combine(app, "sub", "nested.txt"), "nested-resource");
        File.WriteAllText(Path.Combine(app, "Strings.resx"), Resx("Hallo"));
        File.WriteAllText(Path.Combine(app, "Strings.de.resx"), Resx("Hello-de"));
        File.WriteAllText(Path.Combine(app, "program.scs"), "func main() { }");

        var psi = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = app,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("build");
        psi.ArgumentList.Add("--nologo");
        psi.ArgumentList.Add("-v:q");
        psi.Environment["NUGET_PACKAGES"] = Path.Combine(root, "packages");

        using var proc = Process.Start(psi)!;
        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"Build failed: {await stderr}{await stdout}");
        }

        var output = Path.Combine(app, "bin", "Debug", "net11.0");
        var main = Assembly.Load(File.ReadAllBytes(Path.Combine(output, project + ".dll")));
        var names = main.GetManifestResourceNames();
        Assert.Contains($"{project}.data.txt", names);
        Assert.Contains("Custom.Nested", names);
        Assert.Contains($"{project}.Strings.resources", names);

        Assert.Equal("hello-resource", ReadText(main, $"{project}.data.txt"));
        Assert.Equal("nested-resource", ReadText(main, "Custom.Nested"));

        var satellitePath = Path.Combine(output, "de", project + ".resources.dll");
        Assert.True(File.Exists(satellitePath));
        var satellite = Assembly.Load(File.ReadAllBytes(satellitePath));
        Assert.Contains($"{project}.Strings.de.resources", satellite.GetManifestResourceNames());

        Directory.Delete(root, true);
    }

    private static string ReadText(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Resx(string value) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <root>
          <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
          <resheader name="version"><value>2.0</value></resheader>
          <resheader name="reader"><value>System.Windows.Forms.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
          <resheader name="writer"><value>System.Windows.Forms.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
          <data name="Greeting" xml:space="preserve"><value>{value}</value></data>
        </root>
        """;
}
