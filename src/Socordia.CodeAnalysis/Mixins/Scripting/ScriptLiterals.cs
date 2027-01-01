using System.Globalization;
using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Mixins.Scripting;

// Writes a text as a literal of a type.
internal static class ScriptLiterals
{
    public static string? Write(string value, string type, IReadOnlyList<string>? enumMembers)
    {
        var culture = CultureInfo.InvariantCulture;
        const NumberStyles integer = NumberStyles.AllowLeadingSign;

        if (enumMembers is not null)
        {
            var member = NameText.LastSegment(value.Replace("::", ".", StringComparison.Ordinal));
            return enumMembers.Contains(member) ? $"{type}::{member}" : null;
        }

        return ScriptTypeNames.Normalize(type) switch
        {
            "string" => Quote(value),
            "bool" => value is "true" or "false" ? value : null,
            "char" => value.Length == 1 && value is not ("'" or "\\") ? $"'{value}'" : null,
            "i32" => int.TryParse(value, integer, culture, out _) ? value : null,
            "i64" => long.TryParse(value, integer, culture, out _) ? value + "L" : null,
            "u32" => uint.TryParse(value, integer, culture, out _) ? value + "u" : null,
            "u64" => ulong.TryParse(value, integer, culture, out _) ? value + "UL" : null,
            "i8" => sbyte.TryParse(value, integer, culture, out _) ? $"System.Convert::ToSByte(\"{value}\")" : null,
            "u8" => byte.TryParse(value, integer, culture, out _) ? $"System.Convert::ToByte(\"{value}\")" : null,
            "i16" => short.TryParse(value, integer, culture, out _) ? $"System.Convert::ToInt16(\"{value}\")" : null,
            "u16" => ushort.TryParse(value, integer, culture, out _) ? $"System.Convert::ToUInt16(\"{value}\")" : null,
            "f32" => Real(value) is { } single ? single + "f" : null,
            "f64" => Real(value),
            "decimal" => Real(value) is { } number ? number + "m" : null,
            _ => null
        };
    }

    private static string? Real(string value) =>
        decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out _)
            ? value.Contains('.') ? value : value + ".0"
            : null;

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n")
            .Replace("\t", "\\t") + "\"";
}
