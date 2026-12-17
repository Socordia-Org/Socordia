namespace Socordia.Core.CompilerService.Templates;

// Assembles the template of a mixin. The compiler writes the calls of the method a mixin declaration becomes, so the
// mixin's type carries its own description in the assembly.
//
// Members and rules are built from fragments, so the expansion never searches the text for a placeholder: what the
// code is made of is part of the object graph.
public sealed class MixinTemplateBuilder
{
    private readonly List<string> _typeParameters = [];
    private readonly Dictionary<string, string> _typeParameterDefaults = new(StringComparer.Ordinal);
    private readonly List<MixinParameter> _parameters = [];
    private readonly List<string> _requirements = [];
    private readonly List<string> _implementations = [];
    private readonly List<string> _annotations = [];
    private readonly List<MixinMember> _members = [];
    private readonly List<MixinRule> _rules = [];

    // The `$fields` blocks and rules that are still being filled, innermost last.
    private readonly Stack<Scope> _scopes = new();

    private string _name = string.Empty;
    private MixinKinds _kinds = MixinKinds.Any;

    private List<Fragment>? _member;
    private MixinMemberKind _memberKind;

    public void Name(string name) => _name = name;

    // The value of `MixinKinds`: an `int`, so the compiler writes it as a plain number.
    public void Kinds(int kinds) => _kinds = (MixinKinds)kinds;

    public void TypeParameter(string name) => _typeParameters.Add(name);

    // The default of the type parameter declared last, written as the compiler writes it; it is kept in step with the
    // list of type parameters.
    public void TypeParameterDefault(string parameter, string type) =>
        _typeParameterDefaults[parameter] = type;

    public void Parameter(string name, string type, string defaultValue) =>
        _parameters.Add(new MixinParameter(name, type,
            defaultValue.Length > 0 ? [new Literal(defaultValue)] : []));

    public void Requires(string requirement) => _requirements.Add(requirement);

    public void Implements(string name) => _implementations.Add(name);

    public void Annotation(string text) => _annotations.Add(text);

    // Starts the next member; one that is still open is finished first. `kind` is a value of `MixinMemberKind`, written
    // as a plain number.
    public void Member(int kind)
    {
        FinishMember();

        _member = [];
        _memberKind = (MixinMemberKind)kind;
    }

    public void Literal(string text) => Body().Add(new Literal(text));

    public void Self() => Body().Add(new SelfType());

    public void Argument(string parameter) => Body().Add(new Argument(parameter));

    public void FieldName() => Body().Add(new FieldName());

    public void FieldType() => Body().Add(new FieldType());

    public void ElementType() => Body().Add(new ElementType());

    // `$code(side, expression)`; the code it needs stands in the rules of the template.
    public void RuleCode(string side, string expression) => Body().Add(new RuleCode(side, expression));

    // `$value` inside the code of a rule.
    public void Value() => Body().Add(new Value());

    // `$fields(separator) { … }`: the fragments that follow belong to the body of the repetition until `End()`.
    public void FieldLoop(string separator) => _scopes.Push(new Scope(false, separator, [], []));

    // `$rule(side, Type, …) { … }`: the fragments that follow are the code of the rule until `End()`.
    public void Rule(string side, string types) => _scopes.Push(new Scope(true, side, SplitTypes(types), []));

    public void End()
    {
        if (_scopes.Count == 0)
            throw new InvalidOperationException("The template has no open field loop or rule to close.");

        var scope = _scopes.Pop();

        if (scope.IsRule)
            _rules.Add(new MixinRule(scope.Side, scope.Types, [.. scope.Body]));
        else
            Body().Add(new FieldLoop(scope.Side, [.. scope.Body]));
    }

    public MixinTemplate Build()
    {
        FinishMember();

        return new MixinTemplate(_name, [.. _typeParameters], _kinds, [.. _parameters], [.. _requirements],
            [.. _implementations], [.. _annotations], [.. _members], [.. _rules])
        {
            TypeParameterDefaults = [.. _typeParameters.Select(name =>
                _typeParameterDefaults.TryGetValue(name, out var type) ? type : null)]
        };
    }

    private static string[] SplitTypes(string types) =>
        [.. types.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    // The list the next fragment belongs to: the innermost `$fields` body or rule code, or the member itself.
    private List<Fragment> Body() =>
        _scopes.Count > 0
            ? _scopes.Peek().Body
            : _member ?? throw new InvalidOperationException("The template declares no member to fill.");

    // A loop or rule without `End()` is closed here, so a forgotten call only loses the marker, not the fragments.
    private void FinishMember()
    {
        if (_member is null)
            return;

        while (_scopes.Count > 0)
            End();

        _members.Add(new MixinMember(_memberKind, [.. _member]));
        _member = null;
    }

    // An open `$fields` block or rule: `Side` is the separator of a loop, or the side of a rule.
    private sealed record Scope(bool IsRule, string Side, string[] Types, List<Fragment> Body);
}