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
    private readonly List<string> _genericConstraints = [];
    private readonly List<MixinParameter> _parameters = [];
    private readonly List<string> _requirements = [];
    private readonly List<string> _includes = [];
    private readonly List<string> _implementations = [];
    private readonly List<string> _attributes = [];
    private readonly List<MixinMember> _members = [];
    private readonly List<MixinRule> _rules = [];

    // The `$fields`/`$properties` blocks and rules that are still being filled, innermost last.
    private readonly Stack<Scope> _scopes = new();

    private string _name = string.Empty;
    private MixinKinds _kinds = MixinKinds.Any;

    private List<Fragment>? _member;
    private MixinMemberKind _memberKind;

    // The nodes and lists of the graph that are still being filled, innermost last, and the finished root.
    private readonly Stack<GraphFrame> _graphFrames = new();
    private GraphNode? _graph;

    public void Name(string name) => _name = name;

    // Libraries built by an earlier compiler pass their declaration text here. It is no longer kept, but the method
    // has to stay, or their templates could not be read.
    public void Source(string source)
    {
    }

    // The value of `MixinKinds`: an `int`, so the compiler writes it as a plain number.
    public void Kinds(int kinds) => _kinds = (MixinKinds)kinds;

    public void TypeParameter(string name) => _typeParameters.Add(name);

    // The default of the type parameter declared last, written as the compiler writes it; it is kept in step with the
    // list of type parameters.
    public void TypeParameterDefault(string parameter, string type) =>
        _typeParameterDefaults[parameter] = type;

    // A `where` clause of the type parameters, written as `T : class, IMarker`.
    public void TypeParameterConstraint(string clause) => _genericConstraints.Add(clause);

    public void Parameter(string name, string type, string defaultValue) =>
        _parameters.Add(new MixinParameter(name, type,
            defaultValue.Length > 0 ? [new Literal(defaultValue)] : []));

    public void Requires(string requirement) => _requirements.Add(requirement);

    public void Includes(string reference) => _includes.Add(reference);

    public void Implements(string name) => _implementations.Add(name);

    public void Attribute(string text) => _attributes.Add(text);

    // Starts the next member; one that is still open is finished first. `kind` is a value of `MixinMemberKind`, written
    // as a plain number.
    public void Member(int kind)
    {
        FinishMember();

        _member = [];
        _memberKind = (MixinMemberKind)kind;
    }

    // The last type parameter takes every argument past the fixed ones. A template of an earlier compiler has none.
    private bool _variadicTypeParameter;

    public void Variadic() => _variadicTypeParameter = true;

    // `$types(separator) { … }`: the fragments that follow are the body of the loop over the variadic type parameter
    // until `End()`.
    public void TypeLoop(string name, string separator) =>
        _scopes.Push(new Scope(false, separator, [], [], MixinMemberKind.Other, TypeLoopName: name));

    public void Literal(string text) => Body().Add(new Literal(text));

    public void Self() => Body().Add(new SelfType());

    public void Argument(string parameter) => Body().Add(new Argument(parameter));

    // The name of the member of the current repetition; `kind` is a value of `MixinMemberKind`, written as a number.
    public void MemberName(int kind) => Body().Add(new MemberName((MixinMemberKind)kind));

    public void MemberType(int kind) => Body().Add(new MemberType((MixinMemberKind)kind));

    public void ElementType() => Body().Add(new ElementType());

    // `$code(side, expression)`; the code it needs stands in the rules of the template.
    public void RuleCode(string side, string expression) => Body().Add(new RuleCode(side, expression));

    // `$value` inside the code of a rule.
    public void Value() => Body().Add(new Value());

    // `$fields(separator) { … }` or `$properties(separator) { … }`: the fragments that follow belong to the body of the
    // repetition until `End()`. `kind` is a value of `MixinMemberKind`, written as a number.
    public void MemberLoop(int kind, string separator) =>
        _scopes.Push(new Scope(false, separator, [], [], (MixinMemberKind)kind));

    // `$fields(of: Type) { … }`: the loop repeats over the members of another type. An empty `of` is the included type.
    public void MemberLoopOf(int kind, string of) =>
        _scopes.Push(new Scope(false, string.Empty, [], [], (MixinMemberKind)kind, MemberLoopOf: of));

    // `$rule(side, Type, …) { … }`: the fragments that follow are the code of the rule until `End()`. The member before
    // the rule is finished first, so the graph of the rule does not replace the graph of the last member.
    public void Rule(string side, string types)
    {
        FinishMember();
        _scopes.Push(new Scope(true, side, SplitTypes(types), [], MixinMemberKind.Other));
    }

    // `$let name = $quote { … };` or `$const name = $quote { … };`: the fragments that follow are the quoted body until
    // `End()`. `isConst` is an `int`, so the compiler writes it as a plain number.
    public void Quote(string name, int isConst) =>
        _scopes.Push(new Scope(false, name, [], [], MixinMemberKind.Other, IsQuote: true, IsConst: isConst != 0));

    // `$splice(name)`.
    public void Splice(string name) => Body().Add(new Splice(name));

    public void End()
    {
        if (_scopes.Count == 0)
            throw new InvalidOperationException("The template has no open field loop or rule to close.");

        var scope = _scopes.Pop();

        if (scope.IsRule)
        {
            // The graph of the rule is written before `End()` and belongs to the rule, not to the member.
            _rules.Add(new MixinRule(scope.Side, scope.Types, [.. scope.Body], _graph));
            _graph = null;
        }
        else if (scope.IsQuote)
        {
            // The graph written inside the quote belongs to it, as the graph of a rule does.
            Body().Add(new QuoteBinding(scope.Side, scope.IsConst, [.. scope.Body], _graph));
            _graph = null;
        }
        else if (scope.TypeLoopName is { } typeLoopName)
        {
            Body().Add(new TypeLoop(typeLoopName, scope.Side, [.. scope.Body]));
        }
        else if (scope.MemberLoopOf is { } ofType)
        {
            Body().Add(new MemberLoop(scope.Kind, string.Empty, [.. scope.Body]) { Of = ofType.Length > 0 ? ofType : null });
        }
        else
        {
            Body().Add(new MemberLoop(scope.Kind, scope.Side, [.. scope.Body]));
        }
    }

    // The graph of the member declared last. `BeginNode` opens a node, `BeginList` a list, and `EndGraph` closes the one
    // opened last. With an empty key a node is a child of the open node, or an item of the open list; with a key it is
    // the value of that property. The first node opened outside any other is the root.
    public void BeginNode(string key, string kind) => _graphFrames.Push(new GraphFrame(key, kind, false));

    public void BeginList(string key, string elementType) => _graphFrames.Push(new GraphFrame(key, elementType, true));

    // A plain value as a property, or as an item of the open list. An empty type is a null value.
    public void PrimitiveValue(string key, string type, string text) =>
        Attach(key, new GraphPrimitive(type.Length > 0 ? type : null, type.Length > 0 ? text : null));

    public void EnumValue(string key, string enumType, string member) =>
        Attach(key, new GraphEnum(enumType, member));

    public void EndGraph()
    {
        if (_graphFrames.Count == 0)
            throw new InvalidOperationException("The template has no open graph node or list to close.");

        var frame = _graphFrames.Pop();

        Attach(frame.Key, frame.IsList
            ? new GraphList(frame.Kind, [.. frame.Items])
            : new GraphNode(frame.Kind, [.. frame.Properties], [.. frame.Children]));
    }

    private void Attach(string key, GraphValue value)
    {
        if (_graphFrames.Count == 0)
        {
            _graph = value as GraphNode ?? throw new InvalidOperationException("A graph starts with a node.");
            return;
        }

        var parent = _graphFrames.Peek();

        if (parent.IsList)
            parent.Items.Add(value);
        else if (key.Length > 0)
            parent.Properties.Add(new GraphProperty(key, value));
        else
            parent.Children.Add(value as GraphNode ?? throw new InvalidOperationException("A child is a node."));
    }

    public MixinTemplate Build()
    {
        FinishMember();

        return new MixinTemplate(_name, [.. _typeParameters], _kinds, [.. _parameters], [.. _requirements],
            [.. _implementations], [.. _attributes], [.. _members], [.. _rules])
        {
            TypeParameterDefaults = [.. _typeParameters.Select(name =>
                _typeParameterDefaults.TryGetValue(name, out var type) ? type : null)],
            GenericConstraints = [.. _genericConstraints],
            Includes = [.. _includes],
            VariadicTypeParameter = _variadicTypeParameter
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

        while (_graphFrames.Count > 0)
            EndGraph();

        _members.Add(new MixinMember(_memberKind, [.. _member], _graph));
        _member = null;
        _graph = null;
    }

    // An open `$fields`/`$properties` block or rule: `Side` is the separator of a loop, or the side of a rule, and
    // `Kind` is the member kind of a loop.
    private sealed record Scope(bool IsRule, string Side, string[] Types, List<Fragment> Body, MixinMemberKind Kind,
        bool IsQuote = false, bool IsConst = false, string? TypeLoopName = null, string? MemberLoopOf = null);

    // An open node or list of the graph. `Kind` is the kind of a node, or the element type of a list.
    private sealed class GraphFrame(string key, string kind, bool isList)
    {
        public string Key { get; } = key;
        public string Kind { get; } = kind;
        public bool IsList { get; } = isList;
        public List<GraphProperty> Properties { get; } = [];
        public List<GraphNode> Children { get; } = [];
        public List<GraphValue> Items { get; } = [];
    }
}