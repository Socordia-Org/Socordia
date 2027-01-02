namespace CompilerCompatibility.Tests;

// Helpers that invoke the Socordia compiler (SocordiaC) as a process and
// inspect the emitted assembly by loading it in an isolated context.
public static class CompilerRunner
{
    public static string CompilerDll { get; } = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SocordiaC", "bin", "Debug", "net11.0", "SocordiaC.dll"));

    public static string Compile(string sourceFile) => Compile(sourceFile, null, null, null);

    // The `Globals` type of the compiled program. A program that includes the base library also has the `Globals` of
    // Socordia.Base, which is not the program's, so that one is skipped.
    public static Type ProgramGlobals(System.Reflection.Assembly assembly) =>
        assembly.GetTypes().Single(type => type.Name == "Globals" && !type.Namespace!.StartsWith("Socordia.Base", StringComparison.Ordinal));

    // The base library's sources in the repository, so a test can compile the real Socordia.Base.
    public static string[] BaseLibrarySources { get; } =
    [
        .. Directory
            .GetFiles(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base")),
                "*.scs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
    ];

    // The standard mixins of the base library. They are compiled on their own, because the macro and unit sources of
    // the base library do not compile yet (see DefaultImportTests).
    public static string[] BaseMixinSources { get; } =
    [
        .. Directory.GetFiles(
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins")),
            "*.scs", SearchOption.AllDirectories),
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Attributes",
            "MixinApplied.scs")),
        // `HandlerChain` returns `Option<T>`, so its module comes along.
        .. Directory.GetFiles(
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values")),
            "Option*.scs")
    ];

    // A test source is compiled without Socordia.Base, so the source of `Constructor` comes along when it is included.
    private static IEnumerable<string> WithConstructorMixin(IEnumerable<string> sources)
    {
        var files = sources.ToList();

        if (!files.Any(file => Path.GetFileName(file) == "Constructor.scs")
            && files.Any(file => File.Exists(file) && IncludesConstructor.IsMatch(File.ReadAllText(file))))
        {
            files.Add(BaseMixinSources.Single(file => Path.GetFileName(file) == "Constructor.scs"));
        }

        return files;
    }

    private static readonly System.Text.RegularExpressions.Regex IncludesConstructor =
        new(@"\bincludes\b[^{;\n]*\b(Constructor|Builder|Record)\b");

    // Compiles a source as a library, which needs no entry point.
    public static string CompileLibrary(string sourceFile, string? rootNamespace = null) =>
        CompileWith([sourceFile], "--output-type", "Library",
            "--root-namespace", rootNamespace ?? $"Out{Guid.NewGuid():N}");

    // Compiles several sources with the given extra compiler arguments and returns the output path.
    public static string CompileWith(IEnumerable<string> sources, params string[] arguments) =>
        CompileTo(sources, Path.Combine(Path.GetTempPath(), $"scc_{Guid.NewGuid():N}.dll"), arguments);

    // Compiles several sources to the given output path, which lets a test recompile a reference in place.
    public static string CompileTo(IEnumerable<string> sources, string output, params string[] arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add(CompilerDll);
        foreach (var source in WithConstructorMixin(sources))
        {
            psi.ArgumentList.Add(source);
        }

        foreach (var argument in arguments)
        {
            psi.ArgumentList.Add(argument);
        }

        // Each compilation gets a unique assembly identity unless the test names one, so several outputs can be loaded
        // into the test process side by side. Without it all of them are called `Socordia.Output` and the second
        // load fails with FileLoadException.
        if (!arguments.Contains("--root-namespace"))
        {
            psi.ArgumentList.Add("--root-namespace");
            psi.ArgumentList.Add($"Out{Guid.NewGuid():N}");
        }

        psi.ArgumentList.Add("--output-path");
        psi.ArgumentList.Add(output);

        using var proc = System.Diagnostics.Process.Start(psi)!;
        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();

        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"SocordiaC failed: {stderr}{stdout.Result}");
        }

        return output;
    }

    // reference: a compiled assembly to link against; referenceNamespace: the namespace it was compiled into.
    // rootNamespace: fixed namespace for the output, so a consumer can name it. Random when null.
    public static string Compile(string sourceFile, string? reference, string? referenceNamespace,
        string? rootNamespace)
    {
        var output = Path.Combine(Path.GetTempPath(), $"scc_{Guid.NewGuid():N}.dll");
        var psi = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add(CompilerDll);
        foreach (var source in WithConstructorMixin([sourceFile]))
        {
            psi.ArgumentList.Add(source);
        }

        // Each compilation gets a unique assembly identity, so several outputs can be loaded in one test process.
        psi.ArgumentList.Add("--root-namespace");
        psi.ArgumentList.Add(rootNamespace ?? $"Out{Guid.NewGuid():N}");
        psi.ArgumentList.Add("--output-path");
        psi.ArgumentList.Add(output);

        if (reference is not null && referenceNamespace is not null)
        {
            psi.ArgumentList.Add("--reference");
            psi.ArgumentList.Add(reference);
            psi.ArgumentList.Add("--reference-namespace");
            psi.ArgumentList.Add(referenceNamespace);
        }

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
