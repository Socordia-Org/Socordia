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

    public static readonly LanguageFeature ExpressionTrees = new("expression trees", new TargetFrameworkVersion(7, 0),
        MinimumVersion: 1, Experimental: true, RequiredAssemblies: ["System.Linq.Expressions.dll"]);

    // The short form `Expression<T>` is stable: an expression of type T that is passed as a tree, without a lambda.
    public static readonly LanguageFeature ExpressionShortForm = new("expression short form",
        new TargetFrameworkVersion(7, 0), MinimumVersion: 1, RequiredAssemblies: ["System.Linq.Expressions.dll"]);

    // Every feature in the table above, found by reflection, so a new entry needs no change anywhere else.
    public static IReadOnlyList<LanguageFeature> All { get; } = typeof(LanguageFeatures)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(field => field.FieldType == typeof(LanguageFeature))
        .Select(field => (LanguageFeature)field.GetValue(null)!)
        .ToList();
}
