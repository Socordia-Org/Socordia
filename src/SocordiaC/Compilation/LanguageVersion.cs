namespace SocordiaC.Compilation;

// The language version a project selects, as C# does with LangVersion. `latest` enables every stable feature,
// `experimental` also enables features still in progress, and a number such as `1` enables the features whose minimum
// version is that number or lower.
public readonly record struct LanguageVersion(LanguageVersionKind Kind, int Number = 0)
{
    public static readonly LanguageVersion Latest = new(LanguageVersionKind.Latest);

    public static readonly LanguageVersion Experimental = new(LanguageVersionKind.Experimental);

    // Empty or unset keeps `latest`, so projects that do not select a version compile as before.
    public static bool TryParse(string? text, out LanguageVersion version)
    {
        version = Latest;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var trimmed = text.Trim();
        if (string.Equals(trimmed, "latest", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(trimmed, "experimental", StringComparison.OrdinalIgnoreCase))
        {
            version = Experimental;
            return true;
        }

        if (int.TryParse(trimmed, out var number) && number > 0)
        {
            version = new LanguageVersion(LanguageVersionKind.Number, number);
            return true;
        }

        return false;
    }

    // Whether a feature is available in this version. Experimental features need the `experimental` version.
    public bool Allows(LanguageFeature feature) => Kind switch
    {
        LanguageVersionKind.Experimental => true,
        LanguageVersionKind.Latest => !feature.Experimental,
        _ => !feature.Experimental && feature.MinimumVersion <= Number,
    };

    public override string ToString() => Kind switch
    {
        LanguageVersionKind.Latest => "latest",
        LanguageVersionKind.Experimental => "experimental",
        _ => Number.ToString(),
    };
}

public enum LanguageVersionKind
{
    Latest,
    Experimental,
    Number,
}
