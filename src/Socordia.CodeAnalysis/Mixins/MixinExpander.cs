using System.Text.RegularExpressions;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.Mixins;

// Applies the mixins of an `includes` clause. The declaration of a mixin is parsed again for every type that uses it,
// with `SELF` replaced by that type and the arguments pasted in, so every generated member has its own parent.
public sealed class MixinExpander(List<Message> messages)
{
    private readonly Dictionary<string, MixinSource> _mixins = new(StringComparer.Ordinal);

    // The type declarations of the compilation, so `implement Point includes Equality` can check which kind of type
    // Point is and can reach it for the interfaces and annotations of a mixin.
    private readonly Dictionary<string, ClassDeclaration> _types = new(StringComparer.Ordinal);

    // The mixins a unit declares, each with the text this expander needs to reuse it.
    public void Collect(CompilationUnit unit)
    {
        var documentText = unit.Document.Text.ToString();

        foreach (var type in unit.Declarations.Children.OfType<ClassDeclaration>())
            _types[type.Name] = type;

        foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>())
        {
            if (mixin.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
                continue;

            _mixins[mixin.Name] = new MixinSource(mixin, documentText[span.Start..span.End], documentText);
        }
    }

    // Applies every `includes` clause of the unit, so the generated members are part of the tree afterwards. A mixin
    // declaration is a template for the compiler, so it leaves the tree unless the caller keeps it, as an editor does
    // to show where a member came from.
    public void Expand(CompilationUnit unit, bool keepDeclarations = false)
    {
        var documentText = unit.Document.Text.ToString();

        foreach (var type in unit.Declarations.Children.OfType<ClassDeclaration>().ToList())
            ExpandType(unit, type, documentText);

        foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>().ToList())
            ExpandImplementation(implementation, documentText);

        if (keepDeclarations)
            return;

        foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>().ToList())
            unit.Declarations.Children.Remove(mixin);
    }

    private void ExpandType(CompilationUnit unit, ClassDeclaration type, string documentText)
    {
        if (type.Includes.Count == 0)
            return;

        // A member the type declares itself wins over a generated one, so its signatures are collected first.
        var own = type.Children.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
        var generated = new Dictionary<string, string>(StringComparer.Ordinal);
        var applied = new List<MixinDeclaration>();

        // Every field the type will have, including the ones its mixins declare, so a generated body that reads the
                // fields of the type sees all of them, whichever mixin they come from.
        var fields = PlannedFields(type);

        foreach (var reference in type.Includes.ToList())
        {
            if (Generate(reference, type.Name, KindOf(type), fields, documentText) is not { } mixins)
                continue;

            var original = mixins.Original;
            applied.Add(original);

            type.Annotations.AddRange(original.Annotations);
            type.Implementations.AddRange(mixins.Generated.Implementations);

            var sources = original.Members.ToList();
            var members = mixins.Generated.Members.ToList();

            for (var index = 0; index < members.Count; index++)
            {
                var member = members[index];
                var source = index < sources.Count ? sources[index] : original;

                // A node can only belong to one parent, so it is released from the mixin declaration first.
                mixins.Generated.Children.Remove(member);

                if (member is ImplementationDeclaration block)
                {
                    KeepMembers(block, source, original.Name, own, generated);
                    MoveFieldsTo(type, block, original.Name);

                    if (block.Members.Any())
                    {
                        MarkGenerated(block, source);
                        unit.Declarations.Children.Add(block);
                    }

                    continue;
                }

                if (Suits(member, original.Name, own, generated))
                {
                    MarkGenerated(member, source);
                    type.Children.Add(member);
                }
            }
        }

        CheckRequirements(type, applied);
    }

    // `implement Point includes Equality;` adds the mixin to a type that is declared elsewhere. Its members join this
    // block; interfaces and annotations need the declaration of the type.
    private void ExpandImplementation(ImplementationDeclaration implementation, string documentText)
    {
        if (implementation.Includes.Count == 0)
            return;

        var targetName = implementation.Target.ToString();

        // `implement Point includes X;` names the type plainly, `implement Shop.Point includes X;` qualifies it. The
        // declaration of the type is known under its own name, so the last segment is used when the whole name misses.
        // The generated code then names the type by its name, not by the path it was written with.
        if (!_types.TryGetValue(targetName, out var type)
            && _types.TryGetValue(targetName[(targetName.LastIndexOf('.') + 1)..], out type))
        {
            targetName = type.Name;
        }

        var own = implementation.Members.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
        var generated = new Dictionary<string, string>(StringComparer.Ordinal);
        var applied = new List<MixinDeclaration>();

        foreach (var reference in implementation.Includes.ToList())
        {
            if (Generate(reference, targetName, type is null ? null : KindOf(type),
                    type is null ? null : FieldsOf(type), documentText) is not { } mixins)
                continue;

            var original = mixins.Original;
            applied.Add(original);

            if (mixins.Generated.Implementations.Count > 0 || original.Annotations.Count > 0)
            {
                if (type is null)
                {
                    messages.Add(Message.Error($"Mixin '{original.Name}' adds interfaces or annotations, which need "
                                               + $"the declaration of '{targetName}'."));
                }
                else
                {
                    type.Annotations.AddRange(original.Annotations);
                    type.Implementations.AddRange(mixins.Generated.Implementations);
                }
            }

            var sources = original.Members.ToList();
            var members = mixins.Generated.Members.ToList();

            for (var index = 0; index < members.Count; index++)
            {
                var member = members[index];
                var source = index < sources.Count ? sources[index] : original;

                mixins.Generated.Children.Remove(member);

                if (member is ImplementationDeclaration block)
                {
                    var innerSources = source is ImplementationDeclaration originalBlock
                        ? originalBlock.Members.ToList()
                        : [];

                    var inners = block.Members.ToList();

                    for (var inner = 0; inner < inners.Count; inner++)
                    {
                        var member2 = inners[inner];
                        block.Children.Remove(member2);

                        if (Suits(member2, original.Name, own, generated))
                        {
                            MarkGenerated(member2, inner < innerSources.Count ? innerSources[inner] : source);

                            // A field belongs to the declaration of the type, which an `implement` block cannot carry.
                            if (member2 is VariableStatement field)
                            {
                                if (type is null)
                                {
                                    messages.Add(Message.Error($"Mixin '{original.Name}' adds the field "
                                                               + $"'{field.Name}', which needs the declaration of "
                                                               + $"'{targetName}'."));
                                }
                                else
                                {
                                    type.Children.Add(field);
                                }

                                continue;
                            }

                            implementation.Children.Add(member2);
                        }
                    }

                    continue;
                }

                if (Suits(member, original.Name, own, generated))
                {
                    MarkGenerated(member, source);
                    implementation.Children.Add(member);
                }
            }
        }

        if (type is not null)
            CheckRequirements(type, applied);
    }

    // A field declared inside `implement SELF` belongs to the declaration of the type: an `implement` block carries
    // members only, and the collector reads the fields of a type from its declaration.
    private void MoveFieldsTo(ClassDeclaration type, ImplementationDeclaration block, string mixinName)
    {
        foreach (var field in block.Members.OfType<VariableStatement>().ToList())
        {
            block.Children.Remove(field);
            type.Children.Add(field);
        }
    }

    // Reports every requirement of the applied mixins the type does not fulfil. The type's own interfaces and the
    // ones a mixin added are both considered, so the order of the `includes` clause does not matter.
    private void CheckRequirements(ClassDeclaration type, List<MixinDeclaration> applied)
    {
        var provided = type.Implementations.Select(name => name.ToString()).ToHashSet(StringComparer.Ordinal);

        foreach (var mixin in applied)
        {
            foreach (var requirement in mixin.Requirements)
            {
                var name = requirement.ToString();

                if (provided.Contains(name) || name == type.Name)
                    continue;

                messages.Add(Message.Error(
                    $"Mixin '{mixin.Name}' requires '{name}', which '{type.Name}' does not implement."));
            }
        }
    }

    // Removes the members the type declares itself and the ones another mixin already generated.
    private void KeepMembers(ImplementationDeclaration block, AstNode source, string mixinName, HashSet<string> own,
        Dictionary<string, string> generated)
    {
        var sources = source is ImplementationDeclaration origin ? origin.Members.ToList() : [];
        var members = block.Members.ToList();

        for (var index = 0; index < members.Count; index++)
        {
            var member = members[index];

            if (Suits(member, mixinName, own, generated))
            {
                MarkGenerated(member, index < sources.Count ? sources[index] : source);
                continue;
            }

            block.Children.Remove(member);
        }
    }

    // Generated code stands nowhere in the document the type was written in, so its positions are dropped. Every
    // generated node is tagged with the node of the mixin it was written as, which is where an editor jumps to.
    private static void MarkGenerated(AstNode generated, AstNode origin)
    {
        generated.Tag = origin;

        var children = generated.Children.ToList();
        var origins = origin.Children.ToList();

        for (var index = 0; index < children.Count; index++)
        {
            var childOrigin = index < origins.Count && origins[index].GetType() == children[index].GetType()
                ? origins[index]
                : origin;

            MarkGenerated(children[index], childOrigin);
        }

        generated.Span = null;
    }

    // True when a generated member belongs to the type: not declared by the type itself and not generated before.
    private bool Suits(AstNode member, string mixinName, HashSet<string> own, Dictionary<string, string> generated)
    {
        var key = KeyOf(member);

        if (own.Contains(key))
            return false;

        if (generated.TryGetValue(key, out var other))
        {
            messages.Add(Message.Error(
                $"Mixin '{mixinName}' and mixin '{other}' both declare {Describe(member)}."));
            return false;
        }

        generated[key] = mixinName;
        return true;
    }

    // What a member is called, so two members with the same signature are recognised.
    private static string KeyOf(AstNode member) => member switch
    {
        FunctionDefinition function => "func " + function.Signature.Name.Name + "("
                                       + string.Join(", ", function.Signature.Parameters.Select(p => p.Type.ToString()))
                                       + ")",
        PropertyDeclaration property => "prop " + property.Name,
        IndexerDeclaration => "indexer",
        VariableStatement field => "field " + field.Name,
        EnumMemberDeclaration enumMember => "enum " + enumMember.Name,
        _ => member.GetType().Name
    };

    private static string Describe(AstNode member) => member switch
    {
        FunctionDefinition function => $"'{function.Signature.Name.Name}'",
        PropertyDeclaration property => $"the property '{property.Name}'",
        VariableStatement field => $"the field '{field.Name}'",
        IndexerDeclaration => "an indexer",
        _ => "a member"
    };

    // The kind of type a mixin's `for` clause names.
    private static string KindOf(ClassDeclaration type) => type switch
    {
        InterfaceDeclaration => "interface",
        StructDeclaration => "struct",
        _ => "class"
    };

    // The original mixin declaration and the copy generated for one target, or null after reporting an error.
    private (MixinDeclaration Original, MixinDeclaration Generated)? Generate(MixinReference reference,
        string targetName, string? kind, IReadOnlyList<MixinField>? fields, string documentText)
    {
        if (!_mixins.TryGetValue(reference.Name, out var mixin))
        {
            messages.Add(Message.Error($"Mixin '{reference.Name}' is not known."));
            return null;
        }

        if (kind is not null && mixin.Declaration.TargetKinds.Count > 0
                              && !mixin.Declaration.TargetKinds.Contains(kind))
        {
            messages.Add(Message.Error($"Mixin '{reference.Name}' cannot be used on {kind} '{targetName}', "
                                       + $"it fits {string.Join(" and ", mixin.Declaration.TargetKinds)}."));
            return null;
        }

        if (ApplySource(mixin, reference, targetName, fields, documentText) is not { } generated)
            return null;

        return (mixin.Declaration, generated);
    }

    // Parses the mixin declaration with `SELF` and the `$`-placeholders of the parameters replaced, so the result is
    // the code the type asked for.
    private MixinDeclaration? ApplySource(MixinSource mixin, MixinReference reference, string targetName,
        IReadOnlyList<MixinField>? fields, string documentText)
    {
        var rules = RulesOf(mixin.Source);
        var source = Regex.Replace(WithoutRules(mixin.Source), @"\bSELF\b", targetName);

        // `$fields { … }` stands once per field of the target type. Without the declaration of the type there are no
        // fields to repeat, so a mixin that needs them is reported instead of generating nothing.
        if (source.Contains("$fields"))
        {
            if (fields is null)
            {
                messages.Add(Message.Error($"Mixin '{reference.Name}' reads the fields of '{targetName}', which needs "
                                           + "the declaration of that type in the same compilation."));
                return null;
            }

            source = RepeatPerField(source, fields, rules, reference.Name, targetName);
        }
        var parameters = mixin.Declaration.Parameters.ToList();

        for (var index = 0; index < parameters.Count; index++)
        {
            var parameter = parameters[index];
            var value = ArgumentText(reference, index, parameter, mixin, documentText);

            if (value is null)
            {
                messages.Add(Message.Error(
                    $"Mixin '{reference.Name}' needs an argument for parameter '{parameter.Name}'."));
                return null;
            }

            source = source.Replace("$" + parameter.Name, value);
        }

        var unit = CompilationUnit.FromText("mixin.scs", source);

        if (unit.Messages.Count > 0)
            messages.AddRange(unit.Messages);

        var declaration = unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault();

        if (declaration is not null)
            return declaration;

        messages.Add(Message.Error($"The declaration of mixin '{reference.Name}' could not be read."));

        return null;
    }

    // The source text of the argument for a parameter: by name, by position when no argument is named, or the
    // parameter's own default.
    private static string? ArgumentText(MixinReference reference, int index, ParameterDeclaration parameter,
        MixinSource mixin, string documentText)
    {
        var arguments = reference.Arguments.ToList();

        var named = arguments.FirstOrDefault(argument => argument.Name == parameter.Name);
        if (named is not null)
            return SourceOf(named.Value, documentText);

        if (arguments.All(argument => argument.Name is null) && index < arguments.Count)
            return SourceOf(arguments[index].Value, documentText);

        // A default is written in the mixin's own document, so its span belongs to that text.
        return parameter.DefaultValue is { } fallback ? SourceOf(fallback, mixin.DocumentText) : null;
    }

    // The fields of a type, which a mixin can compare or hash without knowing the type: the targets of `$fields`.
    private static IReadOnlyList<MixinField> FieldsOf(ClassDeclaration type) =>
        type.Children.OfType<VariableStatement>()
            .Select(field => new MixinField(field.Name, field.Type is null ? "" : TypeText(field.Type)))
            .ToList();

    // The declared type of a field as it is written, so a mixin can pick a member by that type.
    private static string TypeText(TypeName type) => type.ToString();

    // The fields the type will have once all its mixins are applied: the ones it declares and the ones the mixins of
    // its `includes` clause bring. A mixin body reads them while it is expanded, so they are collected up front.
    private IReadOnlyList<MixinField> PlannedFields(ClassDeclaration type)
    {
        var fields = FieldsOf(type).ToList();

        foreach (var reference in type.Includes.ToList())
        {
            if (!_mixins.TryGetValue(reference.Name, out var mixin))
                continue;

            var kinds = mixin.Declaration.TargetKinds;

            if (kinds.Count > 0 && !kinds.Contains(KindOf(type)))
                continue;

            foreach (var field in mixin.Declaration.Members.OfType<VariableStatement>())
            {
                if (fields.All(existing => existing.Name != field.Name))
                    fields.Add(new MixinField(field.Name, field.Type is null ? "" : TypeText(field.Type)));
            }
        }

        return fields;
    }

    // Repeats a `$fields { … }` block once per field, with `$field` replaced by the name of the field. A separator
    // between the repetitions, written as `$fields(", ") { … }`, stands between them, which builds a list of fields
    // for a call or an array.
    private string RepeatPerField(string source, IReadOnlyList<MixinField> fields,
        IReadOnlyList<MixinRule> rules, string mixinName, string targetName)
    {
        var result = new System.Text.StringBuilder();
        var index = 0;

        while (index < source.Length)
        {
            var start = source.IndexOf("$fields", index, StringComparison.Ordinal);

            if (start < 0)
            {
                result.Append(source, index, source.Length - index);
                break;
            }

            // `my$fields` is part of an identifier, not the marker.
            if (start > 0 && TextPart(source[start - 1]))
            {
                result.Append(source, index, start + 1 - index);
                index = start + 1;
                continue;
            }

            var after = start + "$fields".Length;
            var separator = ReadSeparator(source, ref after);

            var open = source.IndexOf('{', after);

            if (open < 0)
            {
                result.Append(source, index, after - index);
                index = after;
                continue;
            }

            var close = MatchingBrace(source, open);

            if (close < 0)
            {
                result.Append(source, index, after - index);
                index = after;
                continue;
            }

            result.Append(source, index, start - index);

            var block = source[(open + 1)..close];

            for (var field = 0; field < fields.Count; field++)
            {
                if (field > 0 && separator is not null)
                    result.Append(separator);

                result.Append(PerField(block, fields[field], rules, mixinName, targetName));
            }

            index = close + 1;
        }

        return result.ToString();
    }

    // Substitutes the placeholders of one repetition of a `$fields` block. The expander only provides the mechanism:
    // `$field` is the name of the field, `$code(side, expression)` is replaced by the code the mixin itself declares for
    // the type of that expression, and `$fieldType`/`$elementType` are the declared types as they are written.
    private string PerField(string block, MixinField field, IReadOnlyList<MixinRule> rules, string mixinName,
        string targetName)
    {
        var text = ExpandCodes(block, field, rules, mixinName, targetName);

        text = text.Replace("$fieldType", field.TypeName);

        var element = ArrayElementOf(field.TypeName);

        text = text.Replace("$elementType", element ?? field.TypeName);

        return text.Replace("$field", field.Name);
    }

    // Replaces every `$code(side, expression)` with the code of the rule that fits the type of the expression. Inside
    // an array rule the expression is one element, so `$code` there matches against the element type.
    private string ExpandCodes(string text, MixinField field, IReadOnlyList<MixinRule> rules, string mixinName,
        string targetName)
    {
        var result = new System.Text.StringBuilder();
        var index = 0;

        while (index < text.Length)
        {
            var start = text.IndexOf("$code(", index, StringComparison.Ordinal);

            if (start < 0)
            {
                result.Append(text, index, text.Length - index);
                break;
            }

            var close = text.IndexOf(')', start);

            if (close < 0)
            {
                result.Append(text, index, text.Length - index);
                break;
            }

            result.Append(text, index, start - index);

            var arguments = text[(start + "$code(".Length)..close]
                .Split(',', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            if (arguments.Length != 2)
            {
                result.Append(text, start, close + 1 - start);
                index = close + 1;
                continue;
            }

            var side = arguments[0];
            var subject = arguments[1].Replace("$field", field.Name);

            if (RuleFor(rules, side, field.TypeName) is not { } rule)
            {
                // Without a rule the placeholder would reach the compiler as code and fail far from here. It stands in
                // as an empty text instead, so the message below is the only one the build reports.
                messages.Add(Message.Error($"Mixin '{mixinName}' has no '{side}' rule for the type "
                                           + $"'{field.TypeName}' of field '{field.Name}' on '{targetName}'."));

                result.Append("\"\"");
                index = close + 1;
                continue;
            }

            var code = rule.Code.Replace("$value", subject);

            // The code of an array rule repeats per element, so a `$code` inside it applies to the element type.
            var nested = rule.Types.Contains("*[]") && ArrayElementOf(field.TypeName) is { } element
                ? field with { TypeName = element }
                : field;

            result.Append(ExpandCodes(code, nested, rules, mixinName, targetName));
            index = close + 1;
        }

        return result.ToString();
    }

    // The rule that fits a declared type: an exact type name first, then the array rule, then the rule for any type.
    private static MixinRule? RuleFor(IReadOnlyList<MixinRule> rules, string side, string type)
    {
        var forSide = rules.Where(rule => rule.Side == side).ToList();

        foreach (var rule in forSide)
        {
            if (rule.Types.Any(candidate => candidate == type))
            {
                return rule;
            }
        }

        if (type.EndsWith("[]", StringComparison.Ordinal)
            && forSide.FirstOrDefault(rule => rule.Types.Contains("*[]")) is { } array)
        {
            return array;
        }

        return forSide.FirstOrDefault(rule => rule.Types.Contains("*"));
    }

    // The element type of an array, or null for anything else.
    private static string? ArrayElementOf(string typeName) =>
        typeName.EndsWith("[]", StringComparison.Ordinal) && !typeName.Contains(',')
            ? typeName[..^2]
            : null;

    // The rules a mixin declares with `$rule(side, Type, …) { … }`, read from the source of the mixin. A rule names the
    // side it belongs to (`write`, `read`, …) and the declared types it applies to; `*[]` matches every array and `*`
    // every other type.
    private static IReadOnlyList<MixinRule> RulesOf(string source)
    {
        var rules = new List<MixinRule>();
        var index = 0;

        while (index < source.Length)
        {
            var start = source.IndexOf("$rule(", index, StringComparison.Ordinal);

            if (start < 0)
            {
                break;
            }

            var close = source.IndexOf(')', start);
            var open = source.IndexOf('{', close < 0 ? start : close);

            if (close < 0 || open < 0)
            {
                break;
            }

            var end = MatchingBrace(source, open);

            if (end < 0)
            {
                break;
            }

            var arguments = source[(start + "$rule(".Length)..close]
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            if (arguments.Length >= 2)
            {
                rules.Add(new MixinRule(arguments[0], [.. arguments[1..]], source[(open + 1)..end]));
            }

            index = end + 1;
        }

        return rules;
    }

    // The source of the mixin without its `$rule(…) { … }` declarations, which only the expander reads.
    private static string WithoutRules(string source)
    {
        var result = new System.Text.StringBuilder();
        var index = 0;

        while (index < source.Length)
        {
            var start = source.IndexOf("$rule(", index, StringComparison.Ordinal);

            if (start < 0)
            {
                result.Append(source, index, source.Length - index);
                break;
            }

            var close = source.IndexOf(')', start);
            var open = source.IndexOf('{', close < 0 ? start : close);

            if (close < 0 || open < 0)
            {
                result.Append(source, index, source.Length - index);
                break;
            }

            var end = MatchingBrace(source, open);

            if (end < 0)
            {
                result.Append(source, index, source.Length - index);
                break;
            }

            result.Append(source, index, start - index);
            index = end + 1;
        }

        return result.ToString();
    }


    private sealed record MixinField(string Name, string TypeName);

    // A rule a mixin declares for one side and a set of declared types.
    private sealed record MixinRule(string Side, IReadOnlyList<string> Types, string Code);

    // The separator of a `$fields("…")` marker, read from the text after it, or null when there is none. The position
    // moves past the separator, so the block is looked for after it.
    private static string? ReadSeparator(string source, ref int after)
    {
        var cursor = after;

        while (cursor < source.Length && char.IsWhiteSpace(source[cursor]))
            cursor++;

        if (cursor >= source.Length || source[cursor] != '(')
            return null;

        var close = source.IndexOf(')', cursor);

        if (close < 0)
            return null;

        var separator = source[(cursor + 1)..close].Trim();

        if (separator.Length >= 2 && (separator[0] == '"' || separator[0] == '\'') && separator[^1] == separator[0])
            separator = separator[1..^1];

        after = close + 1;

        return separator;
    }

    // The brace that closes the one at `open`, skipping braces inside a string.
    private static int MatchingBrace(string source, int open)
    {
        var depth = 0;

        for (var index = open; index < source.Length; index++)
        {
            switch (source[index])
            {
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;

                    if (depth == 0)
                        return index;

                    break;
                case '"' or '\'':
                    var quote = source[index];

                    for (index++; index < source.Length && source[index] != quote; index++)
                    {
                        if (source[index] == '\\')
                            index++;
                    }

                    break;
            }
        }

        return -1;
    }

    private static bool TextPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    // The text a node was written as, or null when it carries no position.
    private static string? SourceOf(AstNode node, string documentText)
    {
        if (node.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
            return null;

        return documentText[span.Start..span.End];
    }

    private sealed record MixinSource(MixinDeclaration Declaration, string Source, string DocumentText);
}