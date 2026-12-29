namespace Socordia.Core.CompilerService;

// Marks a string that holds a value of another syntax, such as a regular expression or JSON. The names match the values of
// the C# `StringSyntaxAttribute`, so editors and C# consumers read the same mark.
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.ReturnValue, AllowMultiple = false)]
public sealed class StringSyntaxAttribute : Attribute
{
    public const string CSharp = "C#";
    public const string FSharp = "F#";
    public const string VisualBasic = "Visual Basic";
    public const string CompositeFormat = "CompositeFormat";
    public const string DateOnlyFormat = "DateOnlyFormat";
    public const string DateTimeFormat = "DateTimeFormat";
    public const string EnumFormat = "EnumFormat";
    public const string GuidFormat = "GuidFormat";
    public const string Json = "Json";
    public const string NumericFormat = "NumericFormat";
    public const string Regex = "Regex";
    public const string TimeOnlyFormat = "TimeOnlyFormat";
    public const string TimeSpanFormat = "TimeSpanFormat";
    public const string Uri = "Uri";
    public const string Xml = "Xml";

    public StringSyntaxAttribute(string syntax)
    {
        Syntax = syntax;
    }

    public string Syntax { get; }
}
