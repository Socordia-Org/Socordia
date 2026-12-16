namespace SocordiaC.Compilation;

// A language feature with the target framework it needs, the language version it first appears in, and whether it is
// still experimental. Its entry in LanguageFeatures is the one place that records these, for the compiler and the editor.
public sealed record LanguageFeature(string Name, TargetFrameworkVersion MinimumFramework, int MinimumVersion = 1,
    bool Experimental = false)
{
    public bool IsSupportedBy(TargetFrameworkVersion target) => target.IsAtLeast(MinimumFramework);

    public string UnsupportedMessage(TargetFrameworkVersion target) =>
        $"{Name} requires target framework {MinimumFramework} or later (current target framework: {target}).";

    public string UnavailableInVersionMessage(LanguageVersion version) => Experimental
        ? $"{Name} is experimental; select LangVersion 'experimental' to use it (current language version: {version})."
        : $"{Name} requires language version {MinimumVersion} or later (current language version: {version}).";
}
