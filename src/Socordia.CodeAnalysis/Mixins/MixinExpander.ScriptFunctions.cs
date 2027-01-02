using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Mixins.Scripting;

namespace Socordia.CodeAnalysis.Mixins;

// The compile-time functions of a script. They describe types, attributes and text, and know no mixin.
public sealed partial class MixinExpander
{
    private ReflectedMember? ReflectedMemberByName(IReadOnlyList<object?> arguments)
    {
        var reflected = Reflect(ScriptEvaluator.Text(arguments.Count > 0 ? arguments[0] : null));
        return (reflected?.AllMembers ?? reflected?.Members)?.FirstOrDefault(member =>
            member.Name == ScriptEvaluator.Text(arguments.Count > 1 ? arguments[1] : null));
    }

    private bool HasReflectedMember(IReadOnlyList<object?> arguments)
    {
        var member = ReflectedMemberByName(arguments);
        return member is not null
            && (arguments.Count < 3 || ScriptEvaluator.Text(arguments.Count > 2 ? arguments[2] : null) == member.Kind)
            && (arguments.Count < 4 || ScriptEvaluator.Text(arguments.Count > 3 ? arguments[3] : null) == member.Access)
            && (arguments.Count < 5 || ((arguments.Count > 4 ? arguments[4] : null) is bool isStatic && isStatic == member.IsStatic));
    }

    private ReflectedMethod? FindMethod(IReadOnlyList<object?> arguments)
    {
        var typeName = ScriptEvaluator.Text(arguments.Count > 0 ? arguments[0] : null);
        var reflected = Reflect(typeName);
        var methods = MethodsFor(typeName, []).Concat(reflected?.Methods ?? [])
            .Concat((reflected?.BaseTypes ?? []).SelectMany(baseName =>
                _types.GetValueOrDefault(NameText.WithoutTypeArguments(NameText.LastSegment(baseName))) is { } baseType
                    ? MethodsOf(baseType).Select(ReflectedMethodOf) : []))
            .GroupBy(MethodSignature, StringComparer.Ordinal).Select(group => group.First()).ToList();
        var name = ScriptEvaluator.Text(arguments.Count > 1 ? arguments[1] : null);
        var matches = methods.Where(method => method.Name == name)
            .GroupBy(MethodSignature, StringComparer.Ordinal).Select(group => group.First()).ToList();
        if (matches.Count == 0 && Reflect(typeName) is { } reflectedType)
        {
            var declaredBaseNames = reflectedType.BaseTypes.Select(NameText.LastSegment).ToHashSet(StringComparer.Ordinal);
            matches = _types.Values.Where(type => declaredBaseNames.Contains(type.Name))
                .SelectMany(type => MethodsOf(type).Select(ReflectedMethodOf))
                .Where(method => method.Name == name)
                .GroupBy(MethodSignature, StringComparer.Ordinal).Select(group => group.First()).ToList();
        }
        if (arguments.Count < 3 || string.IsNullOrEmpty(ScriptEvaluator.Text(arguments.Count > 2 ? arguments[2] : null)))
            return matches.Count == 1 ? matches[0] : null;
        return matches.FirstOrDefault(method => MethodSignature(method) == ScriptEvaluator.Text(arguments.Count > 2 ? arguments[2] : null));
    }

    private IReadOnlyList<ReflectedMethod> MethodsFor(string typeName, HashSet<ClassDeclaration> seen)
    {
        var type = LookUpType(typeName).Type
            ?? _types.GetValueOrDefault(NameText.WithoutTypeArguments(NameText.LastSegment(typeName)));
        if (type is null || !seen.Add(type)) return [];
        var methods = MethodsOf(type).Select(ReflectedMethodOf).ToList();
        if (type.BaseType is not null) methods.AddRange(MethodsFor(type.BaseType.ToString(), seen));
        foreach (var implementation in type.Implementations) methods.AddRange(MethodsFor(implementation.ToString(), seen));
        return methods.GroupBy(MethodSignature, StringComparer.Ordinal).Select(group => group.First()).ToList();
    }

    private static string MethodSignature(ReflectedMethod method) =>
        $"({string.Join(", ", method.Parameters.Select(parameter => parameter.Type))}) -> {method.ReturnType}";

    private bool HasReflectedModifier(IReadOnlyList<object?> arguments)
    {
        var member = ReflectedMemberByName(arguments);
        var method = Reflect(ScriptEvaluator.Text(arguments.Count > 0 ? arguments[0] : null))?.Methods?.FirstOrDefault(candidate => candidate.Name == ScriptEvaluator.Text(arguments.Count > 1 ? arguments[1] : null));
        return (member?.Modifiers ?? method?.Modifiers)?.Contains(ScriptEvaluator.Text(arguments.Count > 2 ? arguments[2] : null), StringComparer.Ordinal) == true;
    }

    private object? ReflectionFunction(string name, List<object> arguments)
    {
        var a = arguments.Cast<object?>().ToList();
        return name switch
        {
            "isKind" => Reflect(ScriptEvaluator.Text(a.ElementAtOrDefault(0)))?.Kind == ScriptEvaluator.Text(a.ElementAtOrDefault(1)),
            "baseTypes" => Reflect(ScriptEvaluator.Text(a.ElementAtOrDefault(0)))?.BaseTypes ?? [],
            "namespaceOf" => Reflect(ScriptEvaluator.Text(a.ElementAtOrDefault(0)))?.Namespace ?? "",
            "fullNameOf" => Reflect(ScriptEvaluator.Text(a.ElementAtOrDefault(0)))?.FullName ?? "",
            "hasMember" => HasReflectedMember(a),
            "hasMethod" => FindMethod(a) is not null,
            "method" => FindMethod(a),
            "hasModifier" => HasReflectedModifier(a),
            "memberAccess" => ReflectedMemberByName(a)?.Access,
            _ => null
        };
    }

    private bool HasOperator(string typeName, string operatorName)
    {
        var type = Reflect(typeName);
        return type is not null && (operatorName == "[]"
            ? type.HasIndexer
            : type.Operators?.Contains(operatorName, StringComparer.Ordinal) == true);
    }

    private Dictionary<string, ScriptFunction> ScriptFunctions(ScriptContext context)
    {
        var locals = 0;
        var functions = new Dictionary<string, ScriptFunction>(StringComparer.Ordinal);

        void Add(string name, Func<IReadOnlyList<object?>, object?> function) =>
            functions[name] = (arguments, _) => function(arguments);

        static object? At(IReadOnlyList<object?> arguments, int index) =>
            index < arguments.Count ? arguments[index] : null;

        static string Text(IReadOnlyList<object?> arguments, int index) => ScriptEvaluator.Text(At(arguments, index));

        static List<object?> Items(object? list) =>
            list is System.Collections.IEnumerable items and not string ? items.Cast<object?>().ToList() : [];

        ReflectedType? Type(IReadOnlyList<object?> arguments) => Reflect(Text(arguments, 0));

        // Types
        Add("members", a => Type(a)?.Members ?? []);
        Add("member", a => Type(a)?.Members.FirstOrDefault(member => member.Name == Text(a, 1)));
        Add("memberIgnoringCase", a => Type(a)?.Members.FirstOrDefault(member =>
            string.Equals(member.Name, Text(a, 1), StringComparison.OrdinalIgnoreCase)));
        Add("memberType", a => MemberTypeAt(Text(a, 0), Text(a, 1)));
        Add("constructors", a => Type(a)?.Constructors ?? []);
        Add("methods", a => DeclaredMethods(Text(a, 0)));
        Add("hasOperator", a => HasOperator(Text(a, 0), Text(a, 1)));
        Add("events", a => DeclaredEvents(Text(a, 0)));
        Add("declares", a => Declares(Text(a, 0), Text(a, 1)));
        Add("constructionMembers", a => ConstructionMembers(Text(a, 0)));
        Add("mixinOf", a => MixinOf(Text(a, 0), Text(a, 1)));
        Add("simpleName", a => NameText.WithoutTypeArguments(NameText.LastSegment(Text(a, 0))));
        Add("isKnownType", a => Type(a) is not null);
        Add("isKind", a => Type(a)?.Kind == Text(a, 1));
        Add("baseTypes", a => Type(a)?.BaseTypes ?? []);
        Add("namespaceOf", a => Type(a)?.Namespace ?? "");
        Add("fullNameOf", a => Type(a)?.FullName ?? "");
        Add("hasMember", a => HasReflectedMember(a));
        Add("hasMethod", a => FindMethod(a) is not null);
        Add("method", a => FindMethod(a));
        Add("hasModifier", a => HasReflectedModifier(a));
        Add("memberAccess", a => ReflectedMemberByName(a)?.Access);
        Add("isStruct", a => Type(a)?.IsStruct == true);
        Add("canBeNone", a => !ScriptTypeNames.IsPrimitive(Text(a, 0))
                              && (ScriptTypeNames.Normalize(Text(a, 0)) is "string" or "object"
                                  || ScriptTypeNames.ElementOf(Text(a, 0)) is not null
                                  || Type(a)?.IsReference == true));
        Add("isAssignable", a => IsAssignable(Text(a, 0), Text(a, 1)));
        Add("isSameType", a => ScriptTypeNames.Same(Text(a, 0), Text(a, 1)));
        Add("isArray", a => ScriptTypeNames.IsArray(Text(a, 0)));
        Add("isImmutableArray", a => ScriptTypeNames.IsImmutableArray(Text(a, 0)));
        Add("elementOf", a => ScriptTypeNames.ElementOf(Text(a, 0)));
        Add("wideningMethod", a => ScriptTypeNames.Widening(Text(a, 0), Text(a, 1)));
        Add("literal", a => ScriptLiterals.Write(Text(a, 0), Text(a, 1), EnumMembersOf(Text(a, 1))));

        // The attributes of the type the mixin is applied to
        Add("attributes", a => (context.Declaration?.Attributes ?? [])
            .Where(attribute => a.Count == 0 || attribute.Is(Text(a, 0)))
            .Select(attribute => new ReflectedAttribute(MixinSourceText.AttributeArguments(attribute), attribute))
            .ToList());
        Add("argument", a => At(a, 0) is ReflectedAttribute attribute && At(a, 1) is int index
                                                                     && index < attribute.Arguments.Count
            ? attribute.Arguments[index]
            : string.Empty);

        // Lists and text
        Add("list", a => a.ToList());
        Add("append", a => Items(At(a, 0)).Append(At(a, 1)).ToList());
        Add("item", a => At(a, 1) is int index ? Items(At(a, 0)).ElementAtOrDefault(index) : null);
        Add("count", a => Items(At(a, 0)).Count);
        Add("contains", a => Items(At(a, 0)).Contains(At(a, 1)));
        Add("join", a => string.Join(Text(a, 1), Items(At(a, 0)).Select(ScriptEvaluator.Text)));
        Add("split", a => Text(a, 0).Split(Text(a, 1)).ToList<object?>());
        Add("startsWith", a => Text(a, 0).StartsWith(Text(a, 1), StringComparison.Ordinal));
        Add("local", _ => $"__script{locals++}");

        functions["error"] = (a, at) =>
        {
            ReportScript(context, Text(a, 0), at, warning: false);
            return null;
        };
        functions["warning"] = (a, at) =>
        {
            ReportScript(context, Text(a, 0), at, warning: true);
            return null;
        };

        return functions;
    }
}
