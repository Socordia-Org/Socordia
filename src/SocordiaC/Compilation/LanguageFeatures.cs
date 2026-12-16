namespace SocordiaC.Compilation;

public static class LanguageFeatures
{
    public static readonly LanguageFeature AsyncAwait = new("async/await", new TargetFrameworkVersion(11, 0));
}
