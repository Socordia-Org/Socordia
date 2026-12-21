using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace SocordiaC;

public sealed record LooseBuildResult(bool Success, string? Assembly, string? Error);

// Builds a single .scs file that has no project around it into a Debug assembly, with the runtimeconfig.json that
// `dotnet` and the debugger need beside it. The compiler runs in its own process, so its static state never meets the
// state of the caller, and the output lives in a temporary folder so the user's source folder stays untouched.
public static class LooseProgram
{
    public static string OutputDirectory(string source)
    {
        var fullPath = Path.GetFullPath(source);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath)))[..16];

        return Path.Combine(Path.GetTempPath(), "socordia-loose", key);
    }

    // Socordia.Base sits beside the compiler, which copies it there at build time. Every loose program references it, so
    // its units, macros and mixins are available without an import.
    public static string BaseLibraryPath() =>
        Path.Combine(Path.GetDirectoryName(typeof(LooseProgram).Assembly.Location)!, "Socordia.Base.dll");

    public static string OutputAssembly(string source) =>
        Path.Combine(OutputDirectory(source), Path.GetFileNameWithoutExtension(source) + ".dll");

    public static async Task<LooseBuildResult> BuildAsync(string source, CancellationToken cancellationToken = default)
    {
        var assembly = OutputAssembly(source);
        Directory.CreateDirectory(Path.GetDirectoryName(assembly)!);

        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        var baseLibrary = BaseLibraryPath();
        if (!File.Exists(baseLibrary))
            return new(false, null, $"The base library was not found at '{baseLibrary}'.");

        startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
        startInfo.ArgumentList.Add("build");
        startInfo.ArgumentList.Add(Path.GetFullPath(source));
        startInfo.ArgumentList.Add("--output-path");
        startInfo.ArgumentList.Add(assembly);
        startInfo.ArgumentList.Add("--debug-symbols");
        startInfo.ArgumentList.Add("--reference");
        startInfo.ArgumentList.Add(baseLibrary);

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
                return new(false, null, "Could not start 'dotnet' to compile the program.");

            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            var output = (await stdout + await stderr).Trim();
            if (process.ExitCode != 0)
                return new(false, null, output.Length == 0 ? $"The compiler failed ({process.ExitCode})." : output);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new(false, null, $"Could not compile the program: {exception.Message}");
        }

        await File.WriteAllTextAsync(Path.ChangeExtension(assembly, ".runtimeconfig.json"), RuntimeConfigJson(),
            cancellationToken);

        return new(true, assembly, null);
    }

    // The compiler writes no runtimeconfig.json, so one is written for the runtime this process runs on. A later
    // patch of the same major and minor version is accepted.
    public static string RuntimeConfigJson()
    {
        var version = Environment.Version;
        var framework = $"{version.Major}.{version.Minor}.0";

        return $$"""
            {
              "runtimeOptions": {
                "tfm": "net{{version.Major}}.{{version.Minor}}",
                "framework": { "name": "Microsoft.NETCore.App", "version": "{{framework}}" },
                "rollForward": "Major"
              }
            }
            """;
    }
}
