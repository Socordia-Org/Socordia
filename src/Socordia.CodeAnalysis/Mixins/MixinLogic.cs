using System.Globalization;
using System.Text;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Mixins;

internal sealed record MixinLogicParameter(string Name, string Type, bool IsMutable = false);

internal sealed record MixinLogicMember(string Name, string Type, string Kind, bool IsStatic, bool IsReadOnly,
    IReadOnlyList<string> Attributes, IReadOnlyList<MixinLogicParameter> Parameters, bool IsMutable = false,
    string? DefaultValue = null, string? Text = null, IReadOnlyList<string>? Arguments = null);

// Everything a compile-time construct can ask about the type a mixin is applied to.
internal sealed class MixinLogicState
{
    public string Target { get; init; } = "";
    public string Kind { get; init; } = "class";
    public bool IsMutable { get; init; }
    public bool IsStatic { get; init; }
    public Dictionary<string, string> Arguments { get; init; } = new(StringComparer.Ordinal);
    public List<MixinLogicMember> Fields { get; init; } = [];
    public List<MixinLogicMember> Properties { get; init; } = [];
    public List<MixinLogicMember> Methods { get; init; } = [];
    public List<MixinLogicMember> Constructors { get; init; } = [];
    public List<MixinLogicMember> Indexers { get; init; } = [];
    public List<MixinLogicMember> Parameters { get; init; } = [];
    public List<MixinLogicMember> Attributes { get; init; } = [];
    public List<MixinLogicMember> Constants { get; init; } = [];
    public HashSet<string> Interfaces { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Variables { get; } = new(StringComparer.Ordinal);
    public HashSet<string> ConstantsVariables { get; } = new(StringComparer.Ordinal);
    public IReadOnlyList<MixinLogicMember>? CurrentParameters { get; set; }
    public MixinLogicMember? Field { get; set; }
    public MixinLogicMember? Property { get; set; }
    // What a value of the type is built from: the constructor parameters of the base class (`inherited`), then the
    // instance fields that are no internal state (`field`) and the properties with a setter (`property`).
    public List<MixinLogicMember> Members { get; } = [];
    public Action<string>? OnError { get; set; }
    // Reports a warning of the mixin, such as `$warning(...)`. A warning does not stop the compilation.
    public Action<string>? OnWarning { get; set; }
    public int GensymCounter { get; set; }

    // Finds a type by its name, in the compilation or a referenced library. The expander sets it, so a mixin can read
    // the members of a type it is not applied to.
    public Func<string, ClassDeclaration?>? TypeResolver { get; set; }

    // The type named by `of:` or `$hasMemberOf`. A type parameter of the mixin is replaced by the type it is bound to,
    // also inside type arguments, so `List<TSource>` becomes `List<Person>`; any other name goes to the resolver as written.
    public ClassDeclaration? ResolveType(string name) => TypeResolver?.Invoke(BindTypeParameters(name.Trim()));

    private string BindTypeParameters(string name)
    {
        if (Arguments.TryGetValue(name, out var bound))
            return bound.Trim();

        if (!NameText.TryGetTypeArguments(name, out var typeArguments))
            return name;

        var boundArguments = typeArguments.Select(argument => BindTypeParameters(argument.Trim()));
        return $"{NameText.WithoutTypeArguments(name)}<{string.Join(", ", boundArguments)}>";
    }

    public static MixinLogicState FromTarget(Declaration? declaration, string targetName, string kind,
        IReadOnlyDictionary<string, string> arguments,
        IReadOnlyList<(string Name, string Type, bool IsMutable, bool IsStatic, string? DefaultValue)>? fields,
        IReadOnlyList<(string Name, string Type, bool IsMutable, bool IsStatic)>? properties)
    {
        var state = new MixinLogicState
        {
            Target = targetName,
            Kind = kind,
            IsMutable = IsMutableTarget(declaration, kind),
            IsStatic = declaration?.HasModifier(Modifier.Static) == true,
            Arguments = new Dictionary<string, string>(arguments, StringComparer.Ordinal)
        };

        if (declaration is not null)
        {
            state.Attributes.AddRange(declaration.Attributes.Select(attribute => new MixinLogicMember(
                attribute.SimpleName?.ToString() ?? attribute.Name.ToString(), "", "attribute", false, false, [], [],
                Text: MixinSourceText.AttributeText(attribute),
                Arguments: MixinSourceText.AttributeArguments(attribute))));

            switch (declaration)
            {
                case InterfaceDeclaration @interface:
                    state.AddInterface(@interface);
                    break;
                case StructDeclaration structure:
                    state.AddClass(structure);
                    break;
                case ClassDeclaration type:
                    state.AddClass(type);
                    break;
                case EnumDeclaration @enum:
                    state.AddEnum(@enum);
                    break;
                case UnionDeclaration union:
                    state.AddUnion(union);
                    break;
            }
        }

        foreach (var field in fields ?? [])
        {
            var index = state.Fields.FindIndex(member => member.Name == field.Name);
            if (index >= 0)
            {
                state.Fields[index] = state.Fields[index] with { DefaultValue = field.DefaultValue };
            }
            else
            {
                state.Fields.Add(new MixinLogicMember(field.Name, field.Type, "field", field.IsStatic, !field.IsMutable, [], [],
                    IsMutable: field.IsMutable, DefaultValue: field.DefaultValue));
            }

            var constantIndex = state.Constants.FindIndex(member => member.Name == field.Name);
            if (constantIndex >= 0)
                state.Constants[constantIndex] = state.Constants[constantIndex] with { DefaultValue = field.DefaultValue };
        }

        foreach (var property in properties ?? [])
        {
            if (state.Properties.All(member => member.Name != property.Name))
                state.Properties.Add(new MixinLogicMember(property.Name, property.Type, "property", property.IsStatic,
                    !property.IsMutable, [], [], IsMutable: property.IsMutable));
        }

        return state;
    }

    private static bool IsMutableTarget(Declaration? declaration, string kind) => declaration switch
    {
        StructDeclaration structure => structure.HasModifier(Modifier.Mutable),
        ClassDeclaration { FromReference: true } type => !type.FromReferenceValueType && !type.FromReferenceInterface,
        ClassDeclaration => true,
        _ => kind == "class"
    };

    private static bool IsMutableProperty(PropertyDeclaration property) => MixinLogic.IsMutableProperty(property);

    private static bool IsMutableIndexer(IndexerDeclaration indexer) =>
        indexer.Setter is not null || indexer.Getter?.HasModifier(Modifier.Mutable) == true;

    private void AddClass(ClassDeclaration type)
    {
        foreach (var implementation in type.Implementations)
            Interfaces.Add(implementation.ToString());

        foreach (var parameter in type.PrimaryParameters)
            Parameters.Add(new MixinLogicMember(parameter.Name, parameter.Type.ToString(), "parameter", false,
                !parameter.IsMutable, [], [], IsMutable: parameter.IsMutable));

        AddMembers(type.Children);
    }

    private void AddInterface(InterfaceDeclaration type)
    {
        AddMembers(type.Children);
    }

    private void AddEnum(EnumDeclaration type)
    {
        foreach (var member in type.Children.OfType<EnumMemberDeclaration>())
            Constants.Add(new MixinLogicMember(member.Name.ToString(), type.BaseType.ToString(), "constant", true, true, [], []));
    }

    private void AddUnion(UnionDeclaration type)
    {
        AddMembers(type.Children);

        foreach (var caseType in type.CaseTypes)
            Constants.Add(new MixinLogicMember(caseType.ToString(), caseType.ToString(), "constant", true, true, [], []));
    }

    private void AddMembers(IEnumerable<AstNode> members)
    {
        foreach (var member in members)
        {
            switch (member)
            {
                case VariableStatement field:
                    var fieldInfo = new MixinLogicMember(field.Name, field.Type?.ToString() ?? "", "field",
                        field.HasModifier(Modifier.Static), !field.IsMutable,
                        field.Attributes.Select(attribute => attribute.SimpleName ?? "").ToList(),
                        [], IsMutable: field.IsMutable);
                    Fields.Add(fieldInfo);

                    if (!field.IsMutable)
                        Constants.Add(fieldInfo with { Kind = "constant", IsReadOnly = true, IsMutable = false });
                    break;
                case PropertyDeclaration property:
                    var propertyMutable = IsMutableProperty(property);
                    Properties.Add(new MixinLogicMember(property.Name, property.Type?.ToString() ?? "", "property",
                        property.HasModifier(Modifier.Static), !propertyMutable,
                        property.Attributes.Select(attribute => attribute.SimpleName ?? "").ToList(), [],
                        IsMutable: propertyMutable));
                    break;
                case FunctionDefinition function when function is ConstructorDefinition:
                    Constructors.Add(new MixinLogicMember(Target, "", "constructor", false, false,
                        function.Attributes.Select(attribute => attribute.SimpleName ?? "").ToList(),
                        function.Signature.Parameters.Select(ToParameter).ToList()));
                    break;
                case FunctionDefinition function:
                    Methods.Add(new MixinLogicMember(function.Signature.Name.Name,
                        function.Signature.ReturnType?.ToString() ?? "", "method",
                        function.HasModifier(Modifier.Static), false,
                        function.Attributes.Select(attribute => attribute.SimpleName ?? "").ToList(),
                        function.Signature.Parameters.Select(ToParameter).ToList(),
                        IsMutable: function.HasModifier(Modifier.Mutable)));
                    break;
                case IndexerDeclaration indexer:
                    var indexerMutable = IsMutableIndexer(indexer);
                    Indexers.Add(new MixinLogicMember("self",
                        indexer.Getter?.Signature.ReturnType?.ToString()
                        ?? indexer.Setter?.Signature.Parameters.FirstOrDefault()?.Type.ToString() ?? "", "indexer",
                        indexer.HasModifier(Modifier.Static), !indexerMutable,
                        indexer.Attributes.Select(attribute => attribute.SimpleName ?? "").ToList(),
                        (indexer.Getter ?? indexer.Setter)?.Signature.Parameters.Select(ToParameter).ToList() ?? [],
                        IsMutable: indexerMutable));
                    break;
                case ImplementationDeclaration implementation:
                    AddMembers(implementation.Members);
                    break;
            }
        }
    }

    private static MixinLogicParameter ToParameter(ParameterDeclaration parameter) =>
        new(parameter.Name, parameter.Type.ToString(), parameter.IsMutable);
}

internal static class MixinLogic
{
    private static readonly string[] LoopKinds =
        ["fields", "properties", "members", "methods", "parameters", "constructors", "indexers", "attributes", "constants"];

    private static readonly string[] Transforms =
        ["upper", "lower", "pascal", "camel", "snake", "prefix", "suffix", "concat", "length", "trim", "replace",
            "gensym", "raw", "quote"];

    public static string Render(string raw, MixinLogicState state, Func<string, string> renderCode)
    {
        var text = raw.Trim();

        if ((text.StartsWith("$let", StringComparison.Ordinal) && IdentifierEnd(text, "$let".Length))
            || (text.StartsWith("$const", StringComparison.Ordinal) && IdentifierEnd(text, "$const".Length)))
        {
            RenderVariable(text, state);
            return string.Empty;
        }

        if (text.StartsWith("$if", StringComparison.Ordinal) || text.StartsWith("$when", StringComparison.Ordinal)
            || text.StartsWith("$else", StringComparison.Ordinal))
            return RenderIf(text, state, renderCode);

        if (text.StartsWith("$init", StringComparison.Ordinal))
            return RenderInit(text, state, renderCode);

        if (text.StartsWith("$factory", StringComparison.Ordinal))
            return RenderFactory(text, state, renderCode);

        if (text.StartsWith("$type", StringComparison.Ordinal) && IdentifierEnd(text, "$type".Length))
            return RenderType(text, state, renderCode);

        foreach (var kind in LoopKinds)
        {
            if (text.StartsWith("$" + kind, StringComparison.Ordinal)
                && IdentifierEnd(text, kind.Length + 1))
                return RenderLoop(kind, text, state, renderCode);
        }

        if (text.StartsWith("$", StringComparison.Ordinal) && IsWholeExpression(text))
            return ToText(Evaluate(text, state));

        return renderCode(raw);
    }

    public static bool EvaluateCondition(string condition, MixinLogicState state) =>
        Truthy(Evaluate(condition, state));

    // `argN`, the placeholder of the N-th argument of an attribute, so an index past the arguments can be reported.
    internal static bool IsArgumentPlaceholder(string key) =>
        key.Length > 3 && key.StartsWith("arg", StringComparison.Ordinal)
        && key[3..].All(char.IsAsciiDigit);

    // A property a mixin can write: it has a setter, or a getter marked `mutable`.
    internal static bool IsMutableProperty(PropertyDeclaration property) =>
        property.Setter is not null || property.Getter?.HasModifier(Modifier.Mutable) == true;

    // The text of a placeholder with its transforms applied, such as `name|pascal` with the text `user_name`.
    public static string ApplyTransforms(string text, string transforms, MixinLogicState state)
    {
        var quoted = "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

        return ToText(Evaluate(quoted + transforms, state));
    }

    private static void RenderVariable(string text, MixinLogicState state)
    {
        var isConst = text.StartsWith("$const", StringComparison.Ordinal);
        var start = isConst ? "$const".Length : "$let".Length;
        var body = text[start..].Trim().TrimEnd(';').Trim();
        var equals = body.IndexOf('=');

        if (equals <= 0)
        {
            state.OnError?.Invoke($"Compile-time variable '{body}' needs a value.");
            return;
        }

        var name = body[..equals].Trim().TrimStart('$');
        var value = ToText(Evaluate(body[(equals + 1)..], state));
        state.Variables[name] = value;

        if (isConst)
            state.ConstantsVariables.Add(name);
    }

    private static string RenderIf(string text, MixinLogicState state, Func<string, string> renderCode)
    {
        var position = 0;

        while (position < text.Length)
        {
            var conditionStart = -1;
            var conditionEnd = -1;

            if (text[position..].StartsWith("$if", StringComparison.Ordinal))
            {
                conditionStart = position + 3;
            }
            else if (text[position..].StartsWith("$when", StringComparison.Ordinal))
            {
                conditionStart = position + 5;
            }
            else if (text[position..].StartsWith("$else", StringComparison.Ordinal))
            {
                var after = text[(position + 5)..].TrimStart();
                if (after.StartsWith('$'))
                    after = after[1..];
                var skipped = text.Length - after.Length - (position + 5);

                if (after.StartsWith("if", StringComparison.Ordinal) && IdentifierEnd(after, 2))
                    conditionStart = position + 5 + skipped + 2;
                else if (after.StartsWith("when", StringComparison.Ordinal) && IdentifierEnd(after, 4))
                    conditionStart = position + 5 + skipped + 4;
                else
                {
                    var open = text.IndexOf('{', position + 5);
                    if (open < 0)
                        return string.Empty;

                    var close = MatchingBrace(text, open);
                    if (close < 0)
                        return string.Empty;

                    return renderCode(text[(open + 1)..close]);
                }
            }
            else
            {
                break;
            }

            var brace = text.IndexOf('{', conditionStart);
            if (brace < 0)
                return string.Empty;

            var condition = text[conditionStart..brace].Trim();
            var end = MatchingBrace(text, brace);
            if (end < 0)
                return string.Empty;

            if (EvaluateCondition(condition, state))
                return renderCode(text[(brace + 1)..end]);

            position = end + 1;
            while (position < text.Length && char.IsWhiteSpace(text[position]))
                position++;
        }

        return string.Empty;
    }

    private static string RenderInit(string text, MixinLogicState state, Func<string, string> renderCode)
    {
        var brace = text.IndexOf('{');
        if (brace < 0)
            return string.Empty;

        var end = MatchingBrace(text, brace);
        if (end < 0)
            return string.Empty;

        var header = text["$init".Length..brace].Trim();
        var parameters = header.Length == 0
            ? state.Parameters.Count == 0
                ? "()"
                : "(" + string.Join(", ", state.Parameters.Select(parameter =>
                    (parameter.IsMutable ? "mut " : "") + parameter.Name + ": " + parameter.Type)) + ")"
            : header.StartsWith('(') ? header : "(" + header + ")";
        var defaults = string.Join(" ", state.Fields
            .Where(field => !field.IsStatic && !string.IsNullOrWhiteSpace(field.DefaultValue))
            .Select(field => $"self.{field.Name} = {field.DefaultValue};"));
        var body = renderCode(text[(brace + 1)..end]);
        return $"constructor{parameters} {{ {defaults} {body} }}";
    }

    // `$type <Name> { <members> }` generates a class nested in the target. The name is written with the placeholders of the
    // mixin, so `$type SELFBuilder` becomes `PersonBuilder` for `Person`.
    private static string RenderType(string text, MixinLogicState state, Func<string, string> renderCode)
    {
        var brace = text.IndexOf('{');
        if (brace < 0)
            return string.Empty;

        var end = MatchingBrace(text, brace);
        if (end < 0)
            return string.Empty;

        // `SELF` in the name stands for the target, as in the members, so `SELFMirror` becomes `PersonMirror`.
        var name = renderCode(text["$type".Length..brace]).Trim().Replace("SELF", state.Target);
        if (name.Length == 0)
        {
            state.OnError?.Invoke("A generated type needs a name.");
            return string.Empty;
        }

        // The header names the nested type with the placeholder the body uses, so the body's `SELFBox` is the class too.
        var placeholder = renderCode(text["$type".Length..brace]).Trim();
        var body = System.Text.RegularExpressions.Regex.Replace(renderCode(text[(brace + 1)..end]),
            $@"\b{System.Text.RegularExpressions.Regex.Escape(placeholder)}\b", name);
        return $"class {name} {{ {body} }}";
    }

    private static string RenderFactory(string text, MixinLogicState state, Func<string, string> renderCode)
    {
        var brace = text.IndexOf('{');
        if (brace < 0)
            return string.Empty;

        var end = MatchingBrace(text, brace);
        if (end < 0)
            return string.Empty;

        var header = renderCode(text["$factory".Length..brace]).Trim();
        if (header.Length == 0)
        {
            state.OnError?.Invoke("A generated factory needs a name.");
            return string.Empty;
        }

        var signature = header.EndsWith(')') ? header : header + "()";
        var body = renderCode(text[(brace + 1)..end]);
        return $"static func {signature} -> {state.Target} {{ {body} }}";
    }

    private static string RenderLoop(string kind, string text, MixinLogicState state, Func<string, string> renderCode)
    {
        var brace = text.IndexOf('{');
        if (brace < 0)
            return string.Empty;

        var end = MatchingBrace(text, brace);
        if (end < 0)
            return string.Empty;

        var header = text[(kind.Length + 1)..brace].Trim();
        var options = ParseLoopHeader(header, state);

        // `of: Type` repeats over the members of another type, which the resolver finds. Only fields and properties
        // of another type are read; other kinds keep to the type the mixin is applied to.
        // `of: $fieldType` names the declared type of the field the enclosing field loop is on, so a nested rebuild can
        // loop over its members.
        var ofType = options.Of == "$fieldType" ? state.Field?.Type : options.Of;

        var items = ofType is not null
            ? kind == "parameters"
                ? OtherTypeParameters(ofType, state)
                : OtherTypeMembers(kind, ofType, state)
            : kind switch
        {
            "fields" => state.Fields,
            "properties" => state.Properties,
            "members" => state.Members,
            "methods" => state.Methods,
            "parameters" => state.CurrentParameters ?? state.Parameters,
            "constructors" => state.Constructors,
            "indexers" => state.Indexers,
            "attributes" => state.Attributes,
            "constants" => state.Constants,
            _ => []
        };

        if (options.Where is not null)
            items = items.Where(item => Truthy(EvaluateLoopExpression(options.Where, item, kind, state, 0, items.Count))).ToList();

        if (options.Order is not null)
        {
            items = options.Descending
                ? items.OrderByDescending(item => EvaluateLoopExpression(options.Order, item, kind, state, 0, items.Count).ToString(), Comparer<string>.Create(CompareValues)).ToList()
                : items.OrderBy(item => EvaluateLoopExpression(options.Order, item, kind, state, 0, items.Count).ToString(), Comparer<string>.Create(CompareValues)).ToList();
        }

        // `distinct:` keeps the first item of each group, in order, where the group is the value of the expression. The
        // body sees that value as `$group`.
        if (options.Distinct is not null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            items = items.Where(item => seen.Add(ToText(EvaluateLoopExpression(options.Distinct, item, kind, state, 0, items.Count)))).ToList();
        }

        var builder = new StringBuilder();

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var saved = new Dictionary<string, string>(state.Variables, StringComparer.Ordinal);
            var savedParameters = state.CurrentParameters;
            var savedField = state.Field;
            var savedProperty = state.Property;

            SetLoopVariables(kind, item, state, index, items.Count);

            if (options.Distinct is not null)
                state.Variables["group"] = ToText(EvaluateLoopExpression(options.Distinct, item, kind, state, index, items.Count));

            // `outer` names the member of the nearest enclosing field or property loop. Other loops, such as an attribute
            // loop inside it, leave it as it is, so the inner loop can still compare against the member.
            if (kind == "fields" || kind == "properties")
                state.Variables["outer"] = item.Name;

            if (kind == "methods" || kind == "constructors")
                state.CurrentParameters = item.Parameters
                    .Select(parameter => new MixinLogicMember(parameter.Name, parameter.Type, "parameter", false,
                        !parameter.IsMutable, [], [], IsMutable: parameter.IsMutable))
                    .ToList();
            if (kind == "fields")
                state.Field = item;
            if (kind == "properties")
                state.Property = item;

            if (index > 0)
                builder.Append(options.Separator ?? string.Empty);

            builder.Append(renderCode(text[(brace + 1)..end]));

            state.Variables.Clear();
            foreach (var pair in saved)
                state.Variables[pair.Key] = pair.Value;
            state.CurrentParameters = savedParameters;
            state.Field = savedField;
            state.Property = savedProperty;
        }

        return builder.ToString();
    }

    // The fields or properties of another type, as loop items. An unknown type is reported and gives no items.
    private static List<MixinLogicMember> OtherTypeMembers(string kind, string typeName, MixinLogicState state)
    {
        var type = state.ResolveType(typeName);

        if (type is null)
        {
            state.OnError?.Invoke($"Type '{typeName.Trim()}' is not known to the mixin.");
            return [];
        }

        return kind switch
        {
            "fields" => type.Children.OfType<VariableStatement>()
                .Select(field => new MixinLogicMember(field.Name, field.Type?.ToString() ?? "", "field", false, false, [], [],
                    IsMutable: true))
                .ToList(),
            "properties" => type.Children.OfType<PropertyDeclaration>()
                .Select(property => new MixinLogicMember(property.Name, property.Type?.ToString() ?? "", "property", false,
                    !MixinLogic.IsMutableProperty(property), [], [], IsMutable: MixinLogic.IsMutableProperty(property)))
                .ToList(),
            // What a value of the other type is built from: its mutable instance fields that do not begin with `__`, then
            // its mutable properties, the same rule as the members of the type the mixin is included in.
            "members" => type.Children.OfType<VariableStatement>()
                .Where(field => !field.HasModifier(Modifier.Static) && !field.Name.StartsWith("__", StringComparison.Ordinal))
                .Select(field => new MixinLogicMember(field.Name, field.Type?.ToString() ?? "", "field", false, false, [], [],
                    IsMutable: true))
                .Concat(type.Children.OfType<PropertyDeclaration>()
                    .Where(property => MixinLogic.IsMutableProperty(property) && !property.HasModifier(Modifier.Static))
                    .Select(property => new MixinLogicMember(property.Name, property.Type?.ToString() ?? "", "property", false,
                        false, [], [], IsMutable: true)))
                .ToList(),
            _ => []
        };
    }

    // The parameters of the widest declared constructor of another type, as loop items, for `$parameters(of:)`. The
    // widest constructor is the one with the most parameters, the same choice the referenced types make.
    private static List<MixinLogicMember> OtherTypeParameters(string typeName, MixinLogicState state)
    {
        var type = state.ResolveType(typeName);

        if (type is null)
        {
            state.OnError?.Invoke($"Type '{typeName.Trim()}' is not known to the mixin.");
            return [];
        }

        var constructors = type.Children.OfType<ConstructorDefinition>().ToList();
        ConstructorDefinition? widest = null;

        foreach (var constructor in constructors)
        {
            if (widest is null || constructor.Signature.Parameters.Count() > widest.Signature.Parameters.Count())
                widest = constructor;
        }

        // Each parameter is a member of kind `parameter`, as the constructor loops build them for the body.
        return widest is null
            ? []
            : [.. widest.Signature.Parameters.Select(parameter => new MixinLogicMember(parameter.Name, parameter.Type.ToString(),
                "parameter", false, !parameter.IsMutable, [], [], IsMutable: parameter.IsMutable))];
    }

    private static void SetLoopVariables(string kind, MixinLogicMember item, MixinLogicState state, int index, int count)
    {
        var name = kind switch
        {
            "fields" => "field",
            "properties" => "property",
            "members" => "member",
            "methods" => "method",
            "parameters" => "parameter",
            "constructors" => "constructor",
            "indexers" => "indexer",
            "attributes" => "attribute",
            "constants" => "constant",
            _ => "item"
        };

        state.Variables[name] = item.Name;
        state.Variables["name"] = item.Name;
        state.Variables["type"] = item.Type;
        state.Variables["memberType"] = item.Type;
        state.Variables["kind"] = item.Kind;
        state.Variables["index"] = index.ToString(CultureInfo.InvariantCulture);
        state.Variables["count"] = count.ToString(CultureInfo.InvariantCulture);
        state.Variables["first"] = (index == 0).ToString().ToLowerInvariant();
        state.Variables["last"] = (index == count - 1).ToString().ToLowerInvariant();
        state.Variables["isStatic"] = item.IsStatic.ToString().ToLowerInvariant();
        state.Variables["isReadOnly"] = item.IsReadOnly.ToString().ToLowerInvariant();
        state.Variables["isMutable"] = item.IsMutable.ToString().ToLowerInvariant();
        state.Variables["attributes"] = string.Join(",", item.Attributes);
        state.Variables["attributeText"] = item.Text ?? string.Empty;
        state.Variables["arguments"] = string.Join(",", item.Arguments ?? []);

        // Each argument of the attribute on its own, `arg0`, `arg1`, …, so a value with a comma is not split, and the
        // number of arguments in `argCount`. A mixin reads `$arg(n)` as `$argN`.
        var arguments = item.Arguments ?? [];
        state.Variables["argCount"] = arguments.Count.ToString(CultureInfo.InvariantCulture);

        for (var argument = 0; argument < arguments.Count; argument++)
            state.Variables["arg" + argument.ToString(CultureInfo.InvariantCulture)] = arguments[argument];
    }

    private static object EvaluateLoopExpression(string expression, MixinLogicMember item, string kind,
        MixinLogicState state, int index, int count)
    {
        var saved = new Dictionary<string, string>(state.Variables, StringComparer.Ordinal);
        SetLoopVariables(kind, item, state, index, count);
        var value = Evaluate(expression, state);
        state.Variables.Clear();
        foreach (var pair in saved)
            state.Variables[pair.Key] = pair.Value;
        return value;
    }

    // `Of` names another type whose members the loop repeats over, instead of the mixin's own.
    private sealed record LoopOptions(string? Separator, string? Where, string? Order, bool Descending, string? Of = null,
        string? Distinct = null);

    private static LoopOptions ParseLoopHeader(string header, MixinLogicState state)
    {
        var separator = (string?)null;
        var where = (string?)null;
        var order = (string?)null;
        var descending = false;
        var of = (string?)null;
        var distinct = (string?)null;
        var rest = header.Trim();

        if (rest.StartsWith('('))
        {
            var close = MatchingParen(rest, 0);

            if (close > 0)
            {
                var content = rest[1..close].Trim();
                var isOptions = content.StartsWith("where:", StringComparison.Ordinal)
                                || content.StartsWith("order:", StringComparison.Ordinal)
                                || content.StartsWith("descending:", StringComparison.Ordinal)
                                || content.StartsWith("separator:", StringComparison.Ordinal)
                                || content.StartsWith("of:", StringComparison.Ordinal)
                                || content.StartsWith("distinct:", StringComparison.Ordinal);

                if (isOptions)
                {
                    rest = content + rest[(close + 1)..];
                }
                else
                {
                    separator = content.Length > 0 ? ToText(Evaluate(content, state)) : null;
                    rest = rest[(close + 1)..].Trim();
                }
            }
        }

        var positions = new List<(string Name, int Start, int ValueStart)>();

        foreach (var option in new[] { "where", "order", "descending", "separator", "of", "distinct" })
        {
            var index = FindOption(rest, option);
            if (index >= 0)
                positions.Add((option, index, index + option.Length + 1));
        }

        positions.Sort((left, right) => left.Start.CompareTo(right.Start));

        if (positions.Count == 0)
        {
            if (rest.Length > 0)
                separator = ToText(Evaluate(rest, state));
        }
        else
        {
            var leading = rest[..positions[0].Start].Trim();
            if (leading.Length > 0)
                separator = ToText(Evaluate(leading, state));

            for (var index = 0; index < positions.Count; index++)
            {
                var option = positions[index];
                var end = index + 1 < positions.Count ? positions[index + 1].Start : rest.Length;
                var value = rest[option.ValueStart..end].Trim().TrimEnd(',').Trim();

                switch (option.Name)
                {
                    case "where":
                        where = value;
                        break;
                    case "order":
                        order = value;
                        break;
                    case "descending":
                        descending = Truthy(Evaluate(value, state));
                        break;
                    case "separator":
                        separator = ToText(Evaluate(value, state));
                        break;
                    case "of":
                        of = value;
                        break;
                    case "distinct":
                        distinct = value;
                        break;
                }
            }
        }

        return new LoopOptions(separator, where, order, descending, of, distinct);
    }

    private static int FindOption(string text, string option)
    {
        var quote = '\0';
        var depth = 0;

        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];

            if (quote != '\0')
            {
                if (current == quote && (index == 0 || text[index - 1] != '\\'))
                    quote = '\0';
                continue;
            }

            if (current is '"' or '\'')
            {
                quote = current;
                continue;
            }

            if (current is '(' or '[' or '{')
                depth++;
            else if (current is ')' or ']' or '}')
                depth--;

            if (depth != 0 || index + option.Length + 1 > text.Length)
                continue;

            if (string.Compare(text, index, option, 0, option.Length, StringComparison.Ordinal) != 0)
                continue;

            if (index > 0 && (char.IsLetterOrDigit(text[index - 1]) || text[index - 1] == '_'))
                continue;

            var colon = index + option.Length;
            while (colon < text.Length && char.IsWhiteSpace(text[colon]))
                colon++;

            if (colon < text.Length && text[colon] == ':')
                return index;
        }

        return -1;
    }

    private static bool IsWholeExpression(string text)
    {
        if (text.Length == 0 || text[0] != '$')
            return false;

        var index = 1;
        while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_'))
            index++;

        while (index < text.Length && char.IsWhiteSpace(text[index]))
            index++;

        if (index < text.Length && text[index] == '(')
            return MatchingParen(text, index) == text.Length - 1;

        while (index < text.Length && (text[index] == '|' || char.IsWhiteSpace(text[index])
                   || char.IsLetterOrDigit(text[index]) || text[index] is '_' or '(' or ')' or ',' or '"' or '\''))
        {
            if (text[index] == '(')
            {
                var close = MatchingParen(text, index);
                if (close < 0)
                    return false;
                index = close;
            }

            index++;
        }

        return index >= text.Length;
    }

    private static object Evaluate(string expression, MixinLogicState state)
    {
        try
        {
            return new ExpressionParser(expression, state).Parse();
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            state.OnError?.Invoke($"Compile-time expression '{expression.Trim()}' could not be read: {exception.Message}");
            return false;
        }
    }

    private static bool Truthy(object? value) => value switch
    {
        bool boolean => boolean,
        null => false,
        string text => text.Length > 0 && text != "false",
        double number => number != 0,
        _ => false
    };

    private static string ToText(object? value) => value switch
    {
        null => "",
        bool boolean => boolean ? "true" : "false",
        double number => number == Math.Floor(number)
            ? ((long)number).ToString(CultureInfo.InvariantCulture)
            : number.ToString(CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    private static int CompareValues(string left, string right)
    {
        if (double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var leftNumber)
            && double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out var rightNumber))
            return leftNumber.CompareTo(rightNumber);

        return string.Compare(left, right, StringComparison.Ordinal);
    }

    private static int MatchingBrace(string text, int open) => Matching(text, open, '{', '}');

    private static int MatchingParen(string text, int open) => Matching(text, open, '(', ')');

    private static int Matching(string text, int open, char start, char end)
    {
        var depth = 0;
        var quote = '\0';

        for (var index = open; index < text.Length; index++)
        {
            var current = text[index];

            if (quote != '\0')
            {
                if (current == quote && (index == 0 || text[index - 1] != '\\'))
                    quote = '\0';
                continue;
            }

            if (current is '"' or '\'')
            {
                quote = current;
                continue;
            }

            if (current == start)
                depth++;
            else if (current == end && --depth == 0)
                return index;
        }

        return -1;
    }

    private static bool IdentifierEnd(string text, int index) =>
        index >= text.Length || !(char.IsLetterOrDigit(text[index]) || text[index] == '_');

    private sealed class ExpressionParser
    {
        private readonly string _text;
        private readonly MixinLogicState _state;
        private int _position;

        public ExpressionParser(string text, MixinLogicState state)
        {
            _text = text;
            _state = state;
        }

        public object Parse()
        {
            var value = ParseOr();
            SkipWhitespace();

            if (_position < _text.Length)
                throw new FormatException($"Unexpected '{_text[_position]}'.");

            return value;
        }

        private object ParseOr()
        {
            var left = ParseAnd();

            while (Consume("||"))
                left = Truthy(ParseAnd()) || Truthy(left);

            return left;
        }

        private object ParseAnd()
        {
            var left = ParseEquality();

            while (Consume("&&"))
                left = Truthy(ParseEquality()) && Truthy(left);

            return left;
        }

        private object ParseEquality()
        {
            var left = ParseComparison();

            while (true)
            {
                if (Consume("=="))
                    left = Equals(left, ParseComparison());
                else if (Consume("!="))
                    left = !Equals(left, ParseComparison());
                else
                    return left;
            }
        }

        private object ParseComparison()
        {
            var left = ParseAdditive();

            while (true)
            {
                if (Consume("<="))
                    left = Compare(left, ParseAdditive()) <= 0;
                else if (Consume(">="))
                    left = Compare(left, ParseAdditive()) >= 0;
                else if (Consume("<"))
                    left = Compare(left, ParseAdditive()) < 0;
                else if (Consume(">"))
                    left = Compare(left, ParseAdditive()) > 0;
                else
                    return left;
            }
        }

        private object ParseAdditive()
        {
            var left = ParseMultiplicative();

            while (true)
            {
                if (Consume("+"))
                {
                    var right = ParseMultiplicative();
                    left = left is double leftNumber && right is double rightNumber
                        ? leftNumber + rightNumber
                        : ToText(left) + ToText(right);
                }
                else if (Consume("-"))
                {
                    left = Number(left) - Number(ParseMultiplicative());
                }
                else
                {
                    return left;
                }
            }
        }

        private object ParseMultiplicative()
        {
            var left = ParseUnary();

            while (true)
            {
                if (Consume("*"))
                    left = Number(left) * Number(ParseUnary());
                else if (Consume("/"))
                {
                    var right = Number(ParseUnary());
                    left = right == 0 ? 0d : Number(left) / right;
                }
                else if (Consume("%"))
                {
                    var right = Number(ParseUnary());
                    left = right == 0 ? 0d : Number(left) % right;
                }
                else
                    return left;
            }
        }

        private object ParseUnary()
        {
            if (Consume("!"))
                return !Truthy(ParseUnary());
            if (Consume("-"))
                return -Number(ParseUnary());
            return ParsePostfix();
        }

        private object ParsePostfix()
        {
            var value = ParsePrimary();

            while (true)
            {
                SkipWhitespace();

                if (Consume("."))
                {
                    var member = ReadIdentifier();

                    if (Consume("("))
                    {
                        var arguments = ParseArguments();
                        value = CallMethod(value, member, arguments);
                    }
                    else
                    {
                        value = member == "Length" ? ToText(value).Length.ToString(CultureInfo.InvariantCulture) : value;
                    }

                    continue;
                }

                if (!LooksAt("||") && Consume("|"))
                {
                    var transform = ReadIdentifier();
                    var arguments = new List<object>();

                    if (Consume("("))
                        arguments = ParseArguments();

                    value = ApplyTransform(transform, value, arguments);
                    continue;
                }

                return value;
            }
        }

        private object ParsePrimary()
        {
            SkipWhitespace();

            if (_position >= _text.Length)
                throw new FormatException("A value is missing.");

            var current = _text[_position];

            if (current is '"' or '\'')
                return ReadString(current);

            if (char.IsDigit(current) || (current == '.' && _position + 1 < _text.Length
                                                       && char.IsDigit(_text[_position + 1])))
                return ReadNumber();

            if (Consume("("))
            {
                var value = ParseOr();
                if (!Consume(")"))
                    throw new FormatException("')' is missing.");
                return value;
            }

            var identifier = ReadIdentifier();

            if (identifier is "true" or "false")
                return identifier == "true";

            if (identifier == "null")
                return null;

            // `$typeof(Type.member)` takes its path as written: a dotted name is one argument, not a member access on the
            // type's name.
            if (identifier.TrimStart('$') == "typeof" && Consume("("))
            {
                var close = _text.IndexOf(')', _position);
                if (close < 0)
                    throw new FormatException("')' is missing.");

                var path = _text[_position..close].Trim();
                _position = close + 1;
                return TypeOfPath(path);
            }

            if (Consume("("))
            {
                var arguments = ParseArguments();
                return CallFunction(identifier, arguments);
            }

            return Lookup(identifier);
        }

        private List<object> ParseArguments()
        {
            var arguments = new List<object>();
            SkipWhitespace();

            if (Consume(")"))
                return arguments;

            while (true)
            {
                arguments.Add(ParseOr());
                SkipWhitespace();

                if (Consume(")"))
                    return arguments;

                if (!Consume(","))
                    throw new FormatException("',' or ')' is missing.");
            }
        }

        private object Lookup(string name)
        {
            var key = name.TrimStart('$');

            if (key == "type" || key == "target" || key == "SELF")
                return _state.Variables.TryGetValue("type", out var loopType) ? loopType : _state.Target;

            if (key == "kind" && !_state.Variables.ContainsKey("kind"))
                return _state.Kind;

            if (_state.Variables.TryGetValue(key, out var variable))
                return variable;

            // `$outer` is set only by a field or property loop; elsewhere it has no member to name.
            if (key == "outer")
            {
                _state.OnError?.Invoke("`$outer` is used outside a field or property loop, so it names no member.");
                return string.Empty;
            }

            if (key == "isMutable")
                return _state.IsMutable;

            if (key == "isStatic")
                return _state.IsStatic;

            if (_state.Arguments.TryGetValue(key, out var argument))
                return argument;

            if (key == "targetName")
                return _state.Target;

            return key;
        }

        private object CallFunction(string name, List<object> arguments)
        {
            var key = name.TrimStart('$');

            if (Transforms.Contains(key))
                return ApplyTransform(key, arguments.Count > 0 ? arguments[0] : "", arguments.Skip(1).ToList());

            return key switch
            {
                "has" => Has(arguments),
                "attributeCount" => AttributeCount(arguments),
                "attributeCountByHead" => AttributeCountByHead(arguments),
                "nestedAttributeCount" => NestedAttributeCount(arguments),
                "head" => PathHead(ToText(arguments.ElementAtOrDefault(0))),
                "tail" => PathTail(ToText(arguments.ElementAtOrDefault(0))),
                "hasMemberOf" => HasMemberOf(arguments),
                "typeof" => TypeOf(arguments),
                "error" => ReportMixinMessage(arguments, _state.OnError),
                "warning" => ReportMixinMessage(arguments, _state.OnWarning),
                "hasAttribute" => HasAttribute(arguments),
                "implements" => HasInterface(arguments),
                "is" => string.Equals(ToText(arguments.FirstOrDefault()), _state.Kind, StringComparison.Ordinal),
                "isMutable" => IsMutable(arguments),
                "isStatic" => IsStatic(arguments),
                "param" => HasParameter(arguments),
                "fields" => _state.Fields.Count,
                "properties" => _state.Properties.Count,
                "members" => _state.Members.Count,
                "methods" => _state.Methods.Count,
                "constructors" => _state.Constructors.Count,
                "attributes" => _state.Attributes.Count,
                "constants" => _state.Constants.Count,
                _ => throw new FormatException($"Unknown compile-time function '{name}'.")
            };
        }

        // `$attributeCountByHead(Attribute, head)` counts the attributes named `Attribute` whose first argument has the head
        // `head`, so a nested source field counts the attributes that map into it. It names no attribute of its own.
        private object AttributeCountByHead(List<object> arguments)
        {
            var attributeName = ToText(arguments.ElementAtOrDefault(0));
            var head = ToText(arguments.ElementAtOrDefault(1));

            return _state.Attributes.Count(attribute => attribute.Arguments is { Count: > 0 } values
                                                         && string.Equals(PathHead(values[0]), head, StringComparison.Ordinal)
                                                         && (string.Equals(attribute.Name, attributeName, StringComparison.Ordinal)
                                                             || string.Equals(attribute.Name, attributeName + "Attribute", StringComparison.Ordinal)));
        }

        // `$nestedAttributeCount(Attribute, head)` counts like `$attributeCountByHead`, but only the attributes whose path
        // goes into the head (`Address.City`), so a flat mapping of a field of the same name does not count.
        private object NestedAttributeCount(List<object> arguments)
        {
            var attributeName = ToText(arguments.ElementAtOrDefault(0));
            var head = ToText(arguments.ElementAtOrDefault(1));

            return _state.Attributes.Count(attribute => attribute.Arguments is { Count: > 0 } values
                                                         && PathTail(values[0]).Length > 0
                                                         && string.Equals(PathHead(values[0]), head, StringComparison.Ordinal)
                                                         && (string.Equals(attribute.Name, attributeName, StringComparison.Ordinal)
                                                             || string.Equals(attribute.Name, attributeName + "Attribute", StringComparison.Ordinal)));
        }

        // `$head(path)` is the first segment of a dotted path, and `$tail(path)` the rest after it, empty when there is none.
        private static string PathHead(string path)
        {
            var dot = path.IndexOf('.');
            return dot < 0 ? path : path[..dot];
        }

        private static string PathTail(string path)
        {
            var dot = path.IndexOf('.');
            return dot < 0 ? string.Empty : path[(dot + 1)..];
        }

        // `$attributeCount(name)` counts the class attributes whose second argument is `name`, the target of a mapping.
        // `$attributeCount(Attribute, target)` counts the attributes of that class whose first argument is `target`, the
        // layout of `@Ignore` and `@Constant`.
        private object AttributeCount(List<object> arguments)
        {
            if (arguments.Count >= 2)
            {
                var attributeName = ToText(arguments[0]);
                var target = ToText(arguments[1]);

                return _state.Attributes.Count(attribute => attribute.Arguments is { Count: > 0 } values
                                                             && string.Equals(values[0], target, StringComparison.Ordinal)
                                                             && (string.Equals(attribute.Name, attributeName, StringComparison.Ordinal)
                                                                 || string.Equals(attribute.Name, attributeName + "Attribute", StringComparison.Ordinal)));
            }

            var name = ToText(arguments.ElementAtOrDefault(0));

            return _state.Attributes.Count(attribute => attribute.Arguments is { Count: > 1 } values
                                                         && string.Equals(values[1], name, StringComparison.Ordinal));
        }

        private object Has(List<object> arguments)
        {
            var kind = ToText(arguments.ElementAtOrDefault(0));
            var name = ToText(arguments.ElementAtOrDefault(1));

            return MembersOf(kind).Any(item => string.Equals(item.Name, name, StringComparison.Ordinal));
        }

        // `$hasMemberOf(Type, name)`: a field or property of another type, found through the resolver. An unknown type
        // or a missing resolver is reported and the result is false.
        private object HasMemberOf(List<object> arguments)
        {
            var typeName = ToText(arguments.ElementAtOrDefault(0));
            var name = ToText(arguments.ElementAtOrDefault(1));
            var type = _state.ResolveType(typeName);

            if (type is null)
            {
                _state.OnError?.Invoke($"Type '{typeName}' is not known to the mixin.");
                return false;
            }

            return DeclaresMember(type, name, []);
        }

        // `$typeof(Type.member.member)`: the declared type of the last member of the path, read from the type named by
        // the first segment. A segment that names no member is reported and the result is empty.
        private object TypeOf(List<object> arguments) => TypeOfPath(ToText(arguments.ElementAtOrDefault(0)));

        // `$error(text)` and `$warning(text)`: report the text through the channel of the message. The text is the only
        // argument used; a `at:` option is accepted and ignored, because the logic has no source position of the attribute.
        private object ReportMixinMessage(List<object> arguments, Action<string>? channel)
        {
            var text = ToText(arguments.ElementAtOrDefault(0));
            channel?.Invoke(text);
            return string.Empty;
        }

        private object TypeOfPath(string text)
        {
            var path = text.Split('.', StringSplitOptions.RemoveEmptyEntries);

            if (path.Length < 2)
            {
                _state.OnError?.Invoke("A typeof path needs a type and at least one member, such as Person.Address.");
                return string.Empty;
            }

            var type = _state.TypeResolver?.Invoke(path[0]);
            var memberType = string.Empty;

            for (var index = 1; index < path.Length; index++)
            {
                if (type is null)
                {
                    _state.OnError?.Invoke($"Type '{path[index - 1]}' on the path '{string.Join('.', path)}' is not known to the mixin.");
                    return string.Empty;
                }

                var found = MemberTypeOf(type, path[index]);

                if (found is null)
                {
                    _state.OnError?.Invoke($"Member '{path[index]}' is not found on the path '{string.Join('.', path)}'.");
                    return string.Empty;
                }

                memberType = found;

                // The next member is read from the type of this one.
                type = _state.TypeResolver?.Invoke(NameText.WithoutTypeArguments(NameText.LastSegment(memberType)));
            }

            return memberType;
        }

        // The declared type of a field or property of `type`, as written, or null when the type has no such member.
        private static string? MemberTypeOf(ClassDeclaration type, string name)
        {
            var field = type.Children.OfType<VariableStatement>().FirstOrDefault(item => item.Name == name);
            if (field is not null)
                return field.Type?.ToString() ?? string.Empty;

            var property = type.Children.OfType<PropertyDeclaration>().FirstOrDefault(item => item.Name == name);
            return property is null ? null : property.Type?.ToString() ?? string.Empty;
        }

        // A field or property of the type or of a base type. `visited` stops a cycle of base types.
        private bool DeclaresMember(ClassDeclaration type, string name, HashSet<ClassDeclaration> visited)
        {
            if (!visited.Add(type))
                return false;

            if (type.Children.OfType<VariableStatement>().Any(field => field.Name == name)
                || type.Children.OfType<PropertyDeclaration>().Any(property => property.Name == name))
                return true;

            foreach (var inheritance in type.Implementations)
            {
                var baseName = NameText.WithoutTypeArguments(NameText.LastSegment(inheritance.ToString()));

                if (_state.TypeResolver?.Invoke(baseName) is { } baseType && DeclaresMember(baseType, name, visited))
                    return true;
            }

            return false;
        }

        private object IsMutable(List<object> arguments)
        {
            if (arguments.Count < 2)
                return _state.IsMutable;

            var kind = ToText(arguments[0]);
            var name = ToText(arguments[1]);
            var member = MembersOf(kind).FirstOrDefault(item =>
                string.Equals(item.Name, name, StringComparison.Ordinal));

            return member?.IsMutable ?? false;
        }

        private object IsStatic(List<object> arguments)
        {
            if (arguments.Count < 2)
                return _state.IsStatic;

            var kind = ToText(arguments[0]);
            var name = ToText(arguments[1]);
            var member = MembersOf(kind).FirstOrDefault(item =>
                string.Equals(item.Name, name, StringComparison.Ordinal));

            return member?.IsStatic ?? false;
        }

        private IReadOnlyList<MixinLogicMember> MembersOf(string kind) => kind switch
        {
            "field" or "fields" => _state.Fields,
            "property" or "properties" => _state.Properties,
            "member" or "members" => _state.Members,
            "method" or "methods" => _state.Methods,
            "constructor" or "constructors" => _state.Constructors,
            "indexer" or "indexers" => _state.Indexers,
            "parameter" or "parameters" => _state.CurrentParameters ?? _state.Parameters,
            "attribute" or "attributes" => _state.Attributes,
            "constant" or "constants" => _state.Constants,
            _ => []
        };

        private object HasAttribute(List<object> arguments)
        {
            var name = ToText(arguments.FirstOrDefault());
            var expected = arguments.Skip(1).Select(ToText).ToList();

            return _state.Attributes.Any(attribute =>
                (string.Equals(attribute.Name, name, StringComparison.Ordinal)
                 || string.Equals(attribute.Name, name + "Attribute", StringComparison.Ordinal)
                 || attribute.Name.EndsWith(name + "Attribute", StringComparison.Ordinal))
                && (expected.Count == 0
                    || (attribute.Arguments is { } values && values.Count == expected.Count
                    && values.SequenceEqual(expected, StringComparer.Ordinal))));
        }

        private object HasInterface(List<object> arguments)
        {
            var name = ToText(arguments.FirstOrDefault());
            return _state.Interfaces.Any(@interface =>
                string.Equals(@interface, name, StringComparison.Ordinal)
                || @interface.EndsWith("." + name, StringComparison.Ordinal));
        }

        private object HasParameter(List<object> arguments)
        {
            var name = ToText(arguments.FirstOrDefault());
            return (_state.CurrentParameters ?? _state.Parameters).Any(parameter =>
                string.Equals(parameter.Name, name, StringComparison.Ordinal));
        }

        private object CallMethod(object value, string member, List<object> arguments)
        {
            var text = ToText(value);

            return member switch
            {
                "StartsWith" => text.StartsWith(ToText(arguments.ElementAtOrDefault(0)), StringComparison.Ordinal),
                "EndsWith" => text.EndsWith(ToText(arguments.ElementAtOrDefault(0)), StringComparison.Ordinal),
                "Contains" => text.Contains(ToText(arguments.ElementAtOrDefault(0)), StringComparison.Ordinal),
                "ToUpper" or "ToUpperInvariant" => text.ToUpperInvariant(),
                "ToLower" or "ToLowerInvariant" => text.ToLowerInvariant(),
                "Trim" => text.Trim(),
                "Replace" => text.Replace(ToText(arguments.ElementAtOrDefault(0)),
                    ToText(arguments.ElementAtOrDefault(1)), StringComparison.Ordinal),
                _ => throw new FormatException($"Unknown member '{member}'.")
            };
        }

        private object ApplyTransform(string transform, object value, List<object> arguments)
        {
            var text = ToText(value);

            return transform switch
            {
                "upper" => text.ToUpperInvariant(),
                "lower" => text.ToLowerInvariant(),
                "pascal" => Pascal(text),
                "camel" => Camel(text),
                "snake" => Snake(text),
                "prefix" => ToText(arguments.ElementAtOrDefault(0)) + text,
                "suffix" => text + ToText(arguments.ElementAtOrDefault(0)),
                "concat" => text + string.Concat(arguments.Select(ToText)),
                "length" => (double)text.Length,
                "trim" => text.Trim(),
                "replace" => text.Replace(ToText(arguments.ElementAtOrDefault(0)),
                    ToText(arguments.ElementAtOrDefault(1)), StringComparison.Ordinal),
                // The text of a string argument without its quotes, so it can stand in the code as written.
                "raw" => text.Length > 1 && text[0] is '"' or '\'' && text[^1] == text[0] ? text[1..^1] : text,
                // The text as a string literal, escaped, so it can stand in the code as a value.
                "quote" => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal)
                    .Replace("\"", "\\\"", StringComparison.Ordinal) + "\"",
                "gensym" => text + (++_state.GensymCounter).ToString(CultureInfo.InvariantCulture),
                _ => text
            };
        }

        private static string Pascal(string text)
        {
            var builder = new StringBuilder();
            var upper = true;

            foreach (var character in text)
            {
                if (character is '_' or '-' or ' ' or '.')
                {
                    upper = true;
                    continue;
                }

                builder.Append(upper ? char.ToUpperInvariant(character) : character);
                upper = false;
            }

            return builder.ToString();
        }

        private static string Camel(string text)
        {
            var pascal = Pascal(text);
            return pascal.Length == 0 ? pascal : char.ToLowerInvariant(pascal[0]) + pascal[1..];
        }

        private static string Snake(string text)
        {
            var builder = new StringBuilder();

            for (var index = 0; index < text.Length; index++)
            {
                var character = text[index];

                if (character is '-' or ' ' or '.')
                {
                    builder.Append('_');
                    continue;
                }

                if (char.IsUpper(character) && index > 0 && text[index - 1] != '_'
                    && (char.IsLower(text[index - 1]) || (index + 1 < text.Length && char.IsLower(text[index + 1]))))
                    builder.Append('_');

                builder.Append(char.ToLowerInvariant(character));
            }

            return builder.ToString();
        }

        private static bool Equals(object left, object right)
        {
            if (left is double leftNumber && right is double rightNumber)
                return leftNumber == rightNumber;

            return string.Equals(ToText(left), ToText(right), StringComparison.Ordinal);
        }

        private static int Compare(object left, object right) =>
            CompareValues(ToText(left), ToText(right));

        private static double Number(object value)
        {
            if (value is double number)
                return number;

            return double.TryParse(ToText(value), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : 0;
        }

        private string ReadIdentifier()
        {
            SkipWhitespace();
            var start = _position;

            if (_position < _text.Length && _text[_position] == '$')
                _position++;

            while (_position < _text.Length
                   && (char.IsLetterOrDigit(_text[_position]) || _text[_position] == '_'))
                _position++;

            if (_position == start)
                throw new FormatException($"A name is expected at '{_text[_position..]}'.");

            return _text[start.._position];
        }

        private string ReadString(char quote)
        {
            _position++;
            var builder = new StringBuilder();

            while (_position < _text.Length)
            {
                var current = _text[_position++];

                if (current == quote)
                    return builder.ToString();

                if (current == '\\' && _position < _text.Length)
                {
                    var escaped = _text[_position++];
                    builder.Append(escaped switch
                    {
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        _ => escaped
                    });
                    continue;
                }

                builder.Append(current);
            }

            throw new FormatException("A string is not closed.");
        }

        private double ReadNumber()
        {
            SkipWhitespace();
            var start = _position;

            while (_position < _text.Length && (char.IsDigit(_text[_position]) || _text[_position] == '.'))
                _position++;

            if (!double.TryParse(_text[start.._position], NumberStyles.Float, CultureInfo.InvariantCulture,
                    out var number))
                throw new FormatException("A number is expected.");

            return number;
        }

        private bool LooksAt(string text)
        {
            SkipWhitespace();
            return _text.AsSpan(_position).StartsWith(text);
        }

        private bool Consume(string token)
        {
            SkipWhitespace();

            if (_position + token.Length > _text.Length
                || string.Compare(_text, _position, token, 0, token.Length, StringComparison.Ordinal) != 0)
                return false;

            _position += token.Length;
            return true;
        }

        private void SkipWhitespace()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
                _position++;
        }
    }
}
