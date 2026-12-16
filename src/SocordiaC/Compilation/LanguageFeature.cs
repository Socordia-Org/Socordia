namespace SocordiaC.Compilation;

public sealed record LanguageFeature(string Name, TargetFrameworkVersion MinimumFramework)
{
    public bool IsSupportedBy(TargetFrameworkVersion target) => target.IsAtLeast(MinimumFramework);

    public string UnsupportedMessage(TargetFrameworkVersion target) =>
        $"{Name} requires target framework {MinimumFramework} or later (current target framework: {target}).";
}
