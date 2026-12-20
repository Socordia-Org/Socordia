namespace SocordiaC.Compilation;

public static class LanguageFeatures
{
    // The central table: every feature that a language version gates is declared here, with its minimum version.
    public static readonly LanguageFeature AsyncAwait = new("async/await", new TargetFrameworkVersion(11, 0),
        MinimumVersion: 1);

    public static readonly LanguageFeature Yield = new("yield return", new TargetFrameworkVersion(10, 0),
        MinimumVersion: 3);

    public static readonly LanguageFeature StaticAbstractInterfaceMembers =
        new("static abstract interface members", new TargetFrameworkVersion(7, 0), MinimumVersion: 3);
}
