namespace SocordiaC.Compilation;

// A language feature with the target framework it needs, the language version it first appears in, whether it is still
// experimental, and the framework assemblies it needs (file names, such as System.Linq.Expressions.dll). Its entry in
// LanguageFeatures is the one place that records these, for the compiler and the editor.
public sealed record LanguageFeature(string Name, TargetFrameworkVersion MinimumFramework, int MinimumVersion = 1,
    bool Experimental = false, IReadOnlyList<string>? RequiredAssemblies = null)
{
    public IReadOnlyList<string> RequiredAssemblies { get; init; } = RequiredAssemblies ?? [];

    public bool IsSupportedBy(TargetFrameworkVersion target) => target.IsAtLeast(MinimumFramework);

    // The required assemblies that are not among the loaded references, by file name, so an error can name them.
    public IReadOnlyList<string> MissingAssemblies(IEnumerable<string> loadedReferences) =>
    [
        .. RequiredAssemblies.Where(required => !loadedReferences.Any(path =>
            string.Equals(Path.GetFileName(path), required, StringComparison.OrdinalIgnoreCase)))
    ];

    public string UnsupportedMessage(TargetFrameworkVersion target) =>
        $"{Name} requires target framework {MinimumFramework} or later (current target framework: {target}).";

    public string UnavailableInVersionMessage(LanguageVersion version) => Experimental
        ? $"{Name} is experimental; select LangVersion 'experimental' to use it (current language version: {version})."
        : $"{Name} requires language version {MinimumVersion} or later (current language version: {version}).";
}
