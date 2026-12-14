using System.Text;

namespace Socordia.CodeAnalysis.Mixins.Templates;

// Writes the declaration a template describes, with the placeholders as they are written in the source. The expansion
// keeps working on that text, so a mixin of a referenced library behaves exactly like one of the compilation.
public static class MixinTemplateRenderer
{
    public static string ToSource(MixinTemplateModel template)
    {
        var text = new StringBuilder();

        text.Append("mixin ").Append(template.Name);

        if (template.Parameters.Count > 0)
            text.Append('(').AppendJoin(", ", template.Parameters.Select(Parameter)).Append(')');

        if (template.TargetKinds.Count > 0)
            text.Append(" for ").AppendJoin(", ", template.TargetKinds);

        foreach (var requirement in template.Requirements)
            text.Append(" requires ").Append(requirement).Append(';');

        text.AppendLine().AppendLine("{");

        foreach (var annotation in template.Annotations)
            text.Append("    ").AppendLine(annotation);

        if (template.Implementations.Count > 0)
            text.Append("    implements ").AppendJoin(", ", template.Implementations).AppendLine(";");

        foreach (var member in template.Members)
            text.Append("    ").AppendLine(Render(member.Body));

        text.Append('}');

        return text.ToString();
    }

    public static string Render(IReadOnlyList<TemplateFragment> body) =>
        string.Concat(body.Select(fragment => fragment switch
        {
            TemplateLiteral literal => literal.Text,
            TemplateSelf => "SELF",
            TemplateArgument argument => "$" + argument.Parameter,
            TemplateFieldLoop loop => "$fields" + (loop.Separator.Length > 0 ? "(\"" + loop.Separator + "\")" : "")
                                                     + "{ " + Render(loop.Body) + " }",
            TemplateFieldName => "$field",
            TemplateFieldType => "$fieldType",
            TemplateElementType => "$elementType",
            TemplateRuleCode code => "$code(" + code.Side + ", " + code.Expression + ")",
            TemplateValue => "$value",
            _ => string.Empty
        }));

    private static string Parameter(MixinParameterTemplate parameter)
    {
        var text = $"{parameter.Name}: {parameter.Type}";

        return parameter.Default.Count > 0
            ? text + " = " + Render(parameter.Default)
            : text;
    }
}