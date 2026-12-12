namespace CompilerCompatibility.Tests;

// Helpers that invoke the Socordia compiler (SocordiaC) as a process and
// inspect the emitted assembly by loading it in an isolated context.
public static class CompilerRunner
{
    public static string CompilerDll { get; } = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SocordiaC", "bin", "Debug", "net11.0", "SocordiaC.dll"));

    public static string Compile(string sourceFile)
    {
        var output = Path.Combine(Path.GetTempPath(), $"scc_{Guid.NewGuid():N}.dll");
        var psi = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add(CompilerDll);
        psi.ArgumentList.Add(sourceFile);
        // Each compilation gets a unique assembly identity, so several outputs can be loaded in one test process.
        psi.ArgumentList.Add("--root-namespace");
        psi.ArgumentList.Add($"Out{Guid.NewGuid():N}");
        psi.ArgumentList.Add("--output-path");
        psi.ArgumentList.Add(output);

        using var proc = System.Diagnostics.Process.Start(psi)!;

        // Read both streams before waiting, so a full pipe cannot block the process and cut the message short.
        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();

        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"SocordiaC failed: {stderr}{stdout}");
        }

        return output;
    }
}
