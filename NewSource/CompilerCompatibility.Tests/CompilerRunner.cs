namespace CompilerCompatibility.Tests;

// Helpers that invoke the Socordia compiler (SocordiaC) as a process and
// inspect the emitted assembly by loading it in an isolated context.
public static class CompilerRunner
{
    public static string CompilerDll { get; } = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SocordiaC", "bin", "Debug", "net10.0", "SocordiaC.dll"));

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
        psi.ArgumentList.Add("--output-path");
        psi.ArgumentList.Add(output);

        using var proc = System.Diagnostics.Process.Start(psi)!;
        proc.WaitForExit();
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"SocordiaC failed: {proc.StandardError.ReadToEnd()}");
        }

        return output;
    }
}
