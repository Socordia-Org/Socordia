using System.Text.RegularExpressions;

namespace SocordiaC.Compilation;

// The framework the output is compiled for. Language features that need runtime support are gated on this version.
public readonly record struct TargetFrameworkVersion(int Major, int Minor) : IComparable<TargetFrameworkVersion>
{
    public static readonly TargetFrameworkVersion Default = new(11, 0);

    public int CompareTo(TargetFrameworkVersion other) =>
        Major != other.Major ? Major.CompareTo(other.Major) : Minor.CompareTo(other.Minor);

    public bool IsAtLeast(TargetFrameworkVersion other) => CompareTo(other) >= 0;

    public static bool TryParse(string? text, out TargetFrameworkVersion version)
    {
        version = Default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        var match = Regex.Match(trimmed, @"^net(?<major>\d+)\.(?<minor>\d+)(?:-[A-Za-z0-9.]+)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            match = Regex.Match(trimmed, @"^\.NETCoreApp,Version=v(?<major>\d+)\.(?<minor>\d+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        if (!match.Success
            || !int.TryParse(match.Groups["major"].Value, out var major)
            || !int.TryParse(match.Groups["minor"].Value, out var minor))
        {
            return false;
        }

        version = new TargetFrameworkVersion(major, minor);
        return true;
    }

    public static TargetFrameworkVersion ParseOrDefault(string? text) =>
        TryParse(text, out var version) ? version : Default;

    public string ToAttributeValue() => $".NETCoreApp,Version=v{Major}.{Minor}";

    public override string ToString() => $"net{Major}.{Minor}";
}
