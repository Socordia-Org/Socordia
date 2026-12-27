using System.Text;

namespace Socordia.CodeAnalysis.Mixins.Templates;

// Writes the declaration a template describes, with the placeholders as they are written in the source. The expansion
// keeps working on that text, so a mixin of a referenced library behaves exactly like one of the compilation.
public static class MixinTemplateRenderer
{
    public static string ToSource(MixinTemplateModel template)
    {
        var text = new StringBuilder();
        var typeParameters = template.TypeParameters.ToHashSet(StringComparer.Ordinal);

        text.Append("mixin ").Append(template.Name);
        if (template.TypeParameters.Count > 0)
            text.Append('<').AppendJoin(", ", template.TypeParameters).Append('>');

        if (template.Parameters.Count > 0)
            text.Append('(').AppendJoin(", ", template.Parameters.Select(parameter => Parameter(parameter, typeParameters)))
                .Append(')');

        if (template.TargetKinds.Count > 0)
            text.Append(" for ").AppendJoin(", ", template.TargetKinds);

        foreach (var requirement in template.Requirements)
            text.Append(" requires ").Append(requirement).Append(';');

        if (template.Includes is { Count: > 0 } includes)
            text.Append(" includes ").AppendJoin(", ", includes);

        foreach (var constraint in template.GenericConstraints ?? [])
            text.Append(" where ").Append(constraint);

        text.AppendLine().AppendLine("{");

        foreach (var attribute in template.Attributes)
            text.Append("    ").AppendLine(attribute);

        if (template.Implementations.Count > 0)
            text.Append("    implements ").AppendJoin(", ", template.Implementations).AppendLine(";");

        foreach (var member in template.Members)
            text.Append("    ").AppendLine(Render(member.Body, typeParameters));

        text.Append('}');

        return text.ToString();
    }

    public static string Render(IReadOnlyList<TemplateFragment> body,
        IReadOnlyCollection<string>? typeParameters = null) =>
        string.Concat(body.Select(fragment => fragment switch
        {
            TemplateLiteral literal => literal.Text,
            TemplateSelf => "SELF",
            TemplateArgument argument when typeParameters is not null && typeParameters.Contains(argument.Parameter) =>
                argument.Parameter,
            TemplateArgument argument => "$" + argument.Parameter + argument.Transforms,
            TemplateMemberLoop loop => "$" + MixinMemberKindText.Plural(loop.Kind) + SeparatorText(loop.Separator)
                                       + "{ " + Render(loop.Body, typeParameters) + " }",
            TemplateMemberName name => "$" + MixinMemberKindText.Singular(name.Kind),
            TemplateMemberType type => "$" + MixinMemberKindText.Singular(type.Kind) + "Type",
            TemplateElementType => "$elementType",
            TemplateRuleCode code => "$code(" + code.Side + ", " + code.Expression + ")",
            TemplateValue => "$value",
            TemplateQuoteBinding quote => (quote.IsConst ? "$const " : "$let ") + quote.Name + " = $quote { "
                                          + Render(quote.Body, typeParameters) + " };",
            TemplateSplice splice => "$splice($" + splice.Name + ")",
            _ => string.Empty
        }));

    // A separator that holds a double quote, such as the operator form `+ ", " +`, is written between single quotes, as it was
    // written in the mixin; any other separator stands between double quotes.
    public static string SeparatorText(string separator) =>
        separator.Length == 0 ? string.Empty : separator.Contains('"') ? "('" + separator + "')" : "(\"" + separator + "\")";

    private static string Parameter(MixinParameterTemplate parameter,
        IReadOnlyCollection<string>? typeParameters = null)
    {
        var text = $"{parameter.Name}: {parameter.Type}";

        return parameter.Default.Count > 0
            ? text + " = " + Render(parameter.Default, typeParameters)
            : text;
    }
}