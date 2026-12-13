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
        _types.TryGetValue(targetName, out var type);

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
        var source = Regex.Replace(mixin.Source, @"\bSELF\b", targetName);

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

            source = RepeatPerField(source, fields);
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
    private static string RepeatPerField(string source, IReadOnlyList<MixinField> fields)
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

                result.Append(PerField(block, fields[field]));
            }

            index = close + 1;
        }

        return result.ToString();
    }

    // Substitutes the placeholders that describe a single field inside a `$fields` block. `$fieldWrite(writer)` stands
    // for the statements that write the field to a `System.IO.BinaryWriter` of that name, `$fieldRead(reader)` for the
    // ones that read it back from a `System.IO.BinaryReader`. A field of a type the runtime writes on its own is
    // written and read directly; any other field is packed and unpacked by the `Pack` and `Unpack` of its own type,
    // with the number of bytes in front so the other side knows where the field ends. That way a mixin packs nested
    // values without knowing a single type, and a field whose type has no `Pack` is reported at the generated member.
    private static string PerField(string block, MixinField field)
    {
        var result = ReplaceMarker(block, "$fieldWrite", field, true);

        result = ReplaceMarker(result, "$fieldRead", field, false);

        return result.Replace("$field", field.Name);
    }

    // Replaces every marker of one kind in the block, and leaves it alone when it is not followed by a receiver.
    private static string ReplaceMarker(string block, string marker, MixinField field, bool write)
    {
        var result = new System.Text.StringBuilder();
        var index = 0;

        while (index < block.Length)
        {
            var start = block.IndexOf(marker, index, StringComparison.Ordinal);

            if (start < 0)
            {
                result.Append(block, index, block.Length - index);
                break;
            }

            var after = start + marker.Length;
            var receiver = ReadMarkerArgument(block, ref after);

            result.Append(block, index, start - index);

            if (receiver is null)
            {
                result.Append(marker);
                index = after;
                continue;
            }

            result.Append(write ? FieldWrite(receiver, field) : FieldRead(receiver, field));
            index = after;
        }

        return result.ToString();
    }

    // The statements that write one field: directly when the runtime writes the type itself, otherwise through the
    // `Pack` of the type of the field, with the length in front. An array writes its element count first and then every
    // element, which is a `Pack` of its own for an element type that is packable.
    private static string FieldWrite(string receiver, MixinField field)
    {
        if (ReaderOf(field.TypeName) is not null)
        {
            return $"{receiver}.Write($field);";
        }

        if (ArrayElementOf(field.TypeName) is { } element)
        {
            return ArrayWrite(receiver, field, element);
        }

        return $"let {Packed(field)} = $field.Pack();{Environment.NewLine}"
               + $"{receiver}.Write({Packed(field)}.Length);{Environment.NewLine}"
               + $"{receiver}.Write({Packed(field)});";
    }

    // The statements that write every element of an array field.
    private static string ArrayWrite(string receiver, MixinField field, string element)
    {
        var array = Elements(field);
        var index = IndexOf(field);

        var write = ArrayWriteElement(receiver, field, element, array, index);

        return string.Join(Environment.NewLine,
            $"let {array} = $field;",
            $"{receiver}.Write({array}.Length);",
            $"let mut {index} = 0;",
            $"while ({index} < {array}.Length) {{",
            $"    {write}",
            $"    {index} = {index} + 1;",
            "}");
    }

    // One element becomes its value or its own bytes with the length in front, the same way a whole field does.
    private static string ArrayWriteElement(string receiver, MixinField field, string element, string array, string index)
    {
        if (ReaderOf(element) is not null)
        {
            return $"{receiver}.Write({array}[{index}]);";
        }

        var bytes = Packed(field);

        return $"let {bytes} = {array}[{index}].Pack();{Environment.NewLine}"
               + $"    {receiver}.Write({bytes}.Length);{Environment.NewLine}"
               + $"    {receiver}.Write({bytes});";
    }

    // The statements that read one field. A field of an own type is read into a copy that is written back afterwards,
    // because the `Unpack` of a value type changes the value it is called on, which would be a local copy of the field.
    private static string FieldRead(string receiver, MixinField field)
    {
        if (ReaderOf(field.TypeName) is { } member)
        {
            return $"$field = {receiver}.{member};";
        }

        if (ArrayElementOf(field.TypeName) is { } element)
        {
            return ArrayRead(receiver, field, element);
        }

        return $"let {LengthOf(field)} = {receiver}.ReadInt32();{Environment.NewLine}"
               + $"let {Packed(field)} = $field;{Environment.NewLine}"
               + $"{Packed(field)}.Unpack({receiver}.ReadBytes({LengthOf(field)}));{Environment.NewLine}"
               + $"$field = {Packed(field)};";
    }

    // The statements that read an array field: the element count, then an array of that length, then every element
    // into it. The length is only known from the data, which is what `T[n]` creates the array for.
    private static string ArrayRead(string receiver, MixinField field, string element)
    {
        var array = Elements(field);
        var index = IndexOf(field);
        var count = CountOf(field);

        var read = ArrayReadElement(receiver, field, element, array, index);

        return string.Join(Environment.NewLine,
            $"let {count} = {receiver}.ReadInt32();",
            $"let mut {array} = {element}[{count}];",
            $"let mut {index} = 0;",
            $"while ({index} < {count}) {{",
            read,
            $"    {index} = {index} + 1;",
            "}",
            $"$field = {array};");
    }

    // One element is read into the array, or unpacked into a copy that is stored back into the array.
    private static string ArrayReadElement(string receiver, MixinField field, string element, string array, string index)
    {
        if (ReaderOf(element) is { } member)
        {
            return $"    {array}[{index}] = {receiver}.{member};";
        }

        var length = LengthOf(field);
        var bytes = BytesOf(field);
        var value = ValueOf(field);

        return string.Join(Environment.NewLine,
            $"    let {length} = {receiver}.ReadInt32();",
            $"    let {bytes} = {receiver}.ReadBytes({length});",
            $"    let {value} = {array}[{index}];",
            $"    {value}.Unpack({bytes});",
            $"    {array}[{index}] = {value};");
    }

    // The element type of `T[]`, or null for anything else. `T[,]` and higher have no length of their own here.
    private static string? ArrayElementOf(string typeName) =>
        typeName.EndsWith("[]", StringComparison.Ordinal) && !typeName.Contains(',')
            ? typeName[..^2]
            : null;

    // The names of the locals an array field needs. The name of the field keeps them apart within one repetition.
    private static string Elements(MixinField field) => "__array_" + field.Name;

    private static string IndexOf(MixinField field) => "__index_" + field.Name;

    private static string CountOf(MixinField field) => "__count_" + field.Name;

    private static string BytesOf(MixinField field) => "__bytes_" + field.Name;

    private static string ValueOf(MixinField field) => "__value_" + field.Name;

    // The names of the locals a nested field needs. The name of the field keeps them apart within one repetition.
    private static string Packed(MixinField field) => "__packed_" + field.Name;

    private static string LengthOf(MixinField field) => "__length_" + field.Name;

    // The receiver written in parentheses after a marker, read from the text after it, and the position past it.
    private static string? ReadMarkerArgument(string source, ref int after)
    {
        var cursor = after;

        while (cursor < source.Length && char.IsWhiteSpace(source[cursor]))
            cursor++;

        if (cursor >= source.Length || source[cursor] != '(')
            return null;

        var close = source.IndexOf(')', cursor);

        if (close < 0)
            return null;

        after = close + 1;

        var argument = source[(cursor + 1)..close].Trim();

        return argument.Length == 0 ? null : argument;
    }

    // The `BinaryReader` member for a declared field type, or null when the type is not one the runtime reads and
    // writes on its own.
    private static string? ReaderOf(string typeName) => typeName switch
    {
        "bool" => "ReadBoolean()",
        "u8" => "ReadByte()",
        "i8" => "ReadSByte()",
        "i16" => "ReadInt16()",
        "u16" => "ReadUInt16()",
        "i32" => "ReadInt32()",
        "u32" => "ReadUInt32()",
        "i64" => "ReadInt64()",
        "u64" => "ReadUInt64()",
        "f32" => "ReadSingle()",
        "f64" => "ReadDouble()",
        "char" => "ReadChar()",
        "string" => "ReadString()",
        _ => null
    };

    // A field of a type, with the name it is declared with and the type as it is written.
    private sealed record MixinField(string Name, string TypeName);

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