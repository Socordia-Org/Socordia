using System.Text;

namespace Socordia.Core.CompilerService.Templates;

// What a mixin declaration compiles to, read from the mixin's type. The declaration leaves the compilation, and its
// members are expanded into every type that includes the mixin, so this description is what remains of it: a tool or
// another compilation reads it instead of the source.
public sealed class MixinTemplate(
    string name,
    string[] typeParameters,
    MixinKinds kinds,
    MixinParameter[] parameters,
    string[] requirements,
    string[] implementations,
    string[] attributes,
    MixinMember[] members,
    MixinRule[] rules)
{
    public string Name { get; } = name;

    public string[] TypeParameters { get; } = typeParameters;

    // The default of each type parameter, aligned with TypeParameters; null where none is written. A template written
    // before defaults existed has none.
    public string?[] TypeParameterDefaults { get; init; } = new string?[typeParameters.Length];

    // The kinds of type the `for` clause names, or Any.
    public MixinKinds Kinds { get; } = kinds;

    public MixinParameter[] Parameters { get; } = parameters;

    // What the target must already provide, as written.
    public string[] Requirements { get; } = requirements;

    // The interfaces the target gains by including the mixin.
    public string[] Implementations { get; } = implementations;

    // The attributes the target gains, as written.
    public string[] Attributes { get; } = attributes;

    // The members the target gains, in the order the mixin declares them.
    public MixinMember[] Members { get; } = members;

    // The code a `$code` placeholder needs, by side and declared type.
    public MixinRule[] Rules { get; } = rules;

    // The `where` clauses of the type parameters, as `T : class, IMarker` each. A template written before constraints
    // existed has none.
    public string[] GenericConstraints { get; init; } = [];

    // Whether the last type parameter takes every argument past the fixed ones. A template written before variadics
    // existed has none.
    public bool VariadicTypeParameter { get; init; }

    // The references of the `includes` clause, as written.
    public string[] Includes { get; init; } = [];

    // The declaration this template describes, with the placeholders as they were written. A tool shows it as the
    // definition of the mixin, because the declaration itself is no longer part of the assembly.
    public string ToSource()
    {
        var text = new StringBuilder();

        text.Append("mixin ").Append(Name);
        if (TypeParameters.Length > 0)
            text.Append('<').AppendJoin(", ", TypeParameters).Append('>');

        if (Parameters.Length > 0)
            text.Append('(').AppendJoin(", ", Parameters.Select(Parameter)).Append(')');

        var kinds = MixinKindNames.Of(Kinds).ToList();

        if (kinds.Count > 0 && Kinds != MixinKinds.Any)
            text.Append(" for ").AppendJoin(", ", kinds);

        foreach (var requirement in Requirements)
            text.Append(" requires ").Append(requirement).Append(';');

        if (Includes.Length > 0)
            text.Append(" includes ").AppendJoin(", ", Includes);

        foreach (var constraint in GenericConstraints)
            text.Append(" where ").Append(constraint);

        text.AppendLine().AppendLine("{");

        var typeParameters = TypeParameters.ToHashSet(StringComparer.Ordinal);

        foreach (var attribute in Attributes)
            text.Append("    ").AppendLine(attribute);

        if (Implementations.Length > 0)
            text.Append("    implements ").AppendJoin(", ", Implementations).AppendLine(";");

        foreach (var member in Members)
            text.Append("    ").AppendLine(Render(member.Body, typeParameters));

        foreach (var rule in Rules)
        {
            text.Append("    $rule(").AppendJoin(", ", [rule.Side, .. rule.Types]).Append(')')
                .Append(" { ").Append(Render(rule.Code, typeParameters)).AppendLine(" }");
        }

        text.Append('}');

        return text.ToString();
    }

    // A separator that holds a double quote, such as the operator form `+ ", " +`, is written between single quotes.
    private static string SeparatorText(string separator) =>
        separator.Length == 0 ? string.Empty : separator.Contains('"') ? "('" + separator + "')" : "(\"" + separator + "\")";

    private static string Parameter(MixinParameter parameter) =>
        parameter.DefaultValue.Length > 0
            ? $"{parameter.Name}: {parameter.Type} = {Render(parameter.DefaultValue)}"
            : $"{parameter.Name}: {parameter.Type}";

    // The fragments as the code they were read from.
    private static string Render(IEnumerable<Fragment> body,
        IReadOnlyCollection<string>? typeParameters = null) =>
        string.Concat(body.Select(fragment => fragment switch
        {
            Literal literal => literal.Text,
            SelfType => "SELF",
            Argument argument when typeParameters is not null && typeParameters.Contains(argument.Parameter) =>
                argument.Parameter,
            Argument argument => "$" + argument.Parameter,
            MemberLoop loop => "$" + MixinMemberKindText.Plural(loop.Kind) + SeparatorText(loop.Separator)
                               + " { " + Render(loop.Body, typeParameters) + " }",
            MemberName name => "$" + MixinMemberKindText.Singular(name.Kind),
            MemberType type => "$" + MixinMemberKindText.Singular(type.Kind) + "Type",
            ElementType => "$elementType",
            RuleCode code => "$code(" + code.Side + ", " + code.Expression + ")",
            Value => "$value",
            QuoteBinding quote => (quote.IsConst ? "$const " : "$let ") + quote.Name + " = $quote { "
                                  + Render(quote.Body, typeParameters) + " };",
            Splice splice => "$splice($" + splice.Name + ")",
            _ => string.Empty
        }));
}