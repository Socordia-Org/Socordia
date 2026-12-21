using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;

namespace Socordia.CodeAnalysis.Mixins;

// A mixin applied to a type, kept for the compiler: the `where` clauses of a generic mixin are checked after the types
// of the compilation exist, because they need the resolved type arguments.
public sealed record MixinApplication(ClassDeclaration Target, MixinReference Reference, MixinDeclaration Mixin);

// Applies the mixins of an `includes` clause. The declaration of a mixin is parsed again for every type that uses it,
// with `SELF` replaced by that type and the arguments pasted in, so every generated member has its own parent.
public sealed class MixinExpander(List<Message> messages)
{
    private readonly Dictionary<string, MixinSource> _mixins = new(StringComparer.Ordinal);

    // The reference of an `includes` clause that is applied to a type, for the constraint check of a generic mixin.
    private readonly List<MixinApplication> _applications = [];

    public IReadOnlyList<MixinApplication> Applications => _applications;

    // The referenced assemblies of the build, where a type that the compilation does not declare is looked up.
    public IEnumerable<string> ReferenceAssemblies { get; init; } = [];

    // The type declarations of the compilation, so `implement Point includes Equality` can check which kind of type
    // Point is and can reach it for the interfaces and annotations of a mixin.
    private readonly Dictionary<string, ClassDeclaration> _types = new(StringComparer.Ordinal);

    // The `implement` blocks of the compilation by their target, so properties declared in one block are seen by a
    // mixin applied through another block. The blocks are read live, so properties generated into them still count.
    private readonly Dictionary<string, List<ImplementationDeclaration>> _implementationBlocks =
        new(StringComparer.Ordinal);

    // The mixins a unit declares, read as the model the expansion applies.
    public void Collect(CompilationUnit unit)
    {
        var documentText = unit.Document.Text.ToString();

        foreach (var type in unit.Declarations.Children.OfType<ClassDeclaration>())
            _types[type.Name] = type;

        foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>())
        {
            if (mixin.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
                continue;

            _mixins[mixin.Name] = new MixinSource(mixin,
                MixinTemplateModelBuilder.FromDeclaration(mixin, documentText));
            CheckConstraintDeclarations(mixin);
        }
    }

    // A mixin of a referenced library left its declaration behind: the compilation reads the template from the type the
    // declaration compiles to. It is written back into a declaration as well, so the editor can show the mixin.
    public void Collect(MixinTemplateModel template)
    {
        var source = MixinTemplateRenderer.ToSource(template);
        var unit = CompilationUnit.FromText("template.scs", source);

        if (unit.Messages.Count > 0)
        {
            messages.AddRange(unit.Messages);
            return;
        }

        if (unit.Declarations.Children.OfType<MixinDeclaration>().FirstOrDefault() is not { } declaration)
        {
            messages.Add(Message.Error($"The template of mixin '{template.Name}' could not be read."));
            return;
        }

        _mixins[template.Name] = new MixinSource(declaration, template);
        CheckConstraintDeclarations(declaration);
    }

    // The constraints a mixin declares are checked without the compiler types first, so a contradiction is reported
    // even when no type includes the mixin. The constraint types themselves are resolved when the mixin is applied.
    private void CheckConstraintDeclarations(MixinDeclaration mixin)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var clause in mixin.GenericConstraints)
        {
            if (!seen.Add(clause.Parameter))
            {
                messages.Add(Message.Error(
                    $"Type parameter '{clause.Parameter}' has more than one constraint clause"));
                continue;
            }

            if (!mixin.TypeParameters.Contains(clause.Parameter))
            {
                messages.Add(Message.Error(
                    $"Type parameter '{clause.Parameter}' is not declared by '{mixin.Name}'"));
                continue;
            }

            var hasStruct = clause.Constraints.Any(constraint => constraint.Kind == GenericConstraintKind.Struct);
            var hasUnmanaged = clause.Constraints.Any(constraint => constraint.Kind == GenericConstraintKind.Unmanaged);
            var hasClass = clause.Constraints.Any(constraint => constraint.Kind == GenericConstraintKind.Class);
            var newIndex = clause.Constraints.FindIndex(constraint => constraint.Kind == GenericConstraintKind.New);
            var valueTypeLike = hasStruct || hasUnmanaged;

            if (valueTypeLike && hasClass)
            {
                messages.Add(Message.Error(
                    $"Type parameter '{clause.Parameter}' cannot have both 'class' and 'struct' constraints"));
            }

            if (hasStruct && hasUnmanaged)
            {
                messages.Add(Message.Error(
                    $"Type parameter '{clause.Parameter}' cannot have both 'struct' and 'unmanaged' constraints"));
            }

            if (valueTypeLike && newIndex >= 0)
            {
                messages.Add(Message.Error(
                    $"Type parameter '{clause.Parameter}' cannot combine 'struct' and 'new()' constraints"));
            }

            if (newIndex >= 0 && newIndex != clause.Constraints.Count - 1)
            {
                messages.Add(Message.Error(
                    $"The 'new()' constraint of '{clause.Parameter}' must be the last constraint"));
            }
        }
    }
    
    // Applies every `includes` clause of the unit, so the generated members are part of the tree afterwards. A mixin
    // declaration is a template for the compiler, so it leaves the tree unless the caller keeps it, as an editor does
    // to show where a member came from.
    public void Expand(CompilationUnit unit, bool keepDeclarations = false)
    {
        var documentText = unit.Document.Text.ToString();

        _implementationBlocks.Clear();

        foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>())
        {
            var targetName = implementation.Target.ToString();
            var name = targetName[(targetName.LastIndexOf('.') + 1)..];

            if (!_implementationBlocks.TryGetValue(name, out var blocks))
                _implementationBlocks[name] = blocks = [];

            blocks.Add(implementation);
        }

        foreach (var type in unit.Declarations.Children.OfType<ClassDeclaration>().ToList())
            ExpandType(unit, type, documentText);

        foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>().ToList())
            ExpandImplementation(implementation, documentText, unit.Document);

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

        // Every field and property the type will have, including the ones its mixins declare, so a generated body that
        // reads them sees all of them, whichever mixin they come from.
        var fields = PlannedFields(type);
        var properties = PlannedProperties(type);

        foreach (var reference in FlattenIncludes(type.Includes))
        {
            if (Generate(reference, type.Name, KindOf(type), fields, properties, documentText, unit.Document) is not { } mixins)
                continue;

            var original = mixins.Original;
            applied.Add(original);

            if (type.Includes.Contains(reference))
                _applications.Add(new MixinApplication(type, reference, original));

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
    private void ExpandImplementation(ImplementationDeclaration implementation, string documentText, TextFile document)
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

        // A type that is not declared in the compilation may come from a referenced assembly. Its fields and properties
        // are then read from the metadata, so a mixin that repeats over them sees the members of that type too.
        // The metadata names a type by its simple name, so the lookup uses the last segment of the written name.
        // The written type arguments stay with the lookup: `ValueTuple<i32, string>` finds ValueTuple`2 with its parameters
        // given those types, so the members the mixin reads carry real types.
        var simpleName = targetName[(targetName.LastIndexOf('.') + 1)..];
        var bareName = simpleName.Contains('<') ? simpleName[..simpleName.IndexOf('<')] : simpleName;
        var typeArguments = simpleName.Contains('<')
            ? SplitTypeArguments(simpleName[(simpleName.IndexOf('<') + 1)..^1])
            : null;
        type ??= ReferencedType.Of(bareName, ReferenceAssemblies, typeArguments);

        var own = implementation.Members.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
        var generated = new Dictionary<string, string>(StringComparer.Ordinal);
        var applied = new List<MixinDeclaration>();

        foreach (var reference in FlattenIncludes(implementation.Includes))
        {
            if (Generate(reference, targetName, type is null ? null : KindOf(type),
                    type is null ? null : FieldsOf(type), type is null ? null : PropertiesOf(type), documentText,
                    document) is not { } mixins)
                continue;

            var original = mixins.Original;
            applied.Add(original);

            // A type of another assembly has no declaration here, so its kinds are checked when it is resolved.
            if (type is null || type.FromReference)
                implementation.MixinTargets.Add(new MixinTargetKinds(original.Name, original.TargetKinds));

            if (type is not null && implementation.Includes.Contains(reference))
                _applications.Add(new MixinApplication(type, reference, original));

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
        generated.Origin = origin;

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
        string targetName, string? kind, IReadOnlyList<MixinField>? fields, IReadOnlyList<MixinField>? properties,
        string documentText, TextFile? document)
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

        if (ApplySource(mixin, reference, targetName, fields, properties, documentText, document) is not { } generated)
            return null;

        return (mixin.Declaration, generated);
    }

    // Reads the template of the mixin for the type that includes it: `SELF` becomes that type, the parameters become the
    // arguments, a `$fields`/`$properties` block stands once per member and `$code` becomes the rule of that member's
    // type. The result is the code the type asked for, parsed like a written declaration.
    private MixinDeclaration? ApplySource(MixinSource mixin, MixinReference reference, string targetName,
        IReadOnlyList<MixinField>? fields, IReadOnlyList<MixinField>? properties, string documentText,
        TextFile? document)
    {
        var template = mixin.Template;
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);

        if (reference.TypeArguments.Count > template.TypeParameters.Count)
        {
            messages.Add(AtReference(
                $"Mixin '{reference.Name}' expects {template.TypeParameters.Count} type argument(s), " +
                $"but {reference.TypeArguments.Count} were given.", reference, document));
            return null;
        }

        for (var index = 0; index < reference.TypeArguments.Count; index++)
        {
            var argument = reference.TypeArguments[index];
            arguments[template.TypeParameters[index]] = SourceOf(argument, documentText) ?? argument.ToString();
        }

        // A type parameter the reference leaves out takes its default. One without a default is an error at the mixin.
        for (var index = reference.TypeArguments.Count; index < template.TypeParameters.Count; index++)
        {
            var name = template.TypeParameters[index];
            var defaults = template.TypeParameterDefaults;
            var defaultText = defaults is not null && index < defaults.Count ? defaults[index] : null;
            if (defaultText is null)
            {
                messages.Add(AtReference(
                    $"Mixin '{reference.Name}' needs {template.TypeParameters.Count} type argument(s); " +
                    $"'{name}' has no default.", reference, document));
                return null;
            }

            arguments[name] = defaultText;
        }

        for (var index = 0; index < template.Parameters.Count; index++)
        {
            var parameter = template.Parameters[index];
            var value = ArgumentText(reference, index, parameter, documentText);

            if (value is null)
            {
                messages.Add(Message.Error(
                    $"Mixin '{reference.Name}' needs an argument for parameter '{parameter.Name}'."));
                return null;
            }

            arguments[parameter.Name] = value;
        }

        // A `$fields`/`$properties` block stands once per member of the target type. Without the declaration of that
        // type there are no members to repeat, so a mixin that reads them is reported instead of generating nothing.
        if (NeedsFields(template.Members) && fields is null)
        {
            messages.Add(Message.Error($"Mixin '{reference.Name}' reads the fields of '{targetName}', which needs "
                                       + "the declaration of that type in the same compilation."));
            return null;
        }

        if (NeedsProperties(template.Members) && properties is null)
        {
            messages.Add(Message.Error($"Mixin '{reference.Name}' reads the properties of '{targetName}', which needs "
                                       + "the declaration of that type in the same compilation."));
            return null;
        }

        // A member whose graph keeps every placeholder is built directly as syntax nodes. The others (a `$fields` or
        // `$properties` block the parser skipped, a rule without a graph, a placeholder inside a string) take the text
        // path as before.
        var instantiated = InstantiateMembers(template, reference, targetName, fields, properties);
        var textMembers = new List<MixinMemberTemplate>();

        for (var index = 0; index < template.Members.Count; index++)
        {
            if (instantiated[index] is null)
                textMembers.Add(template.Members[index]);
        }

        var source = RenderDeclaration(template, targetName, arguments, fields, properties, reference.Name, textMembers);
        var unit = CompilationUnit.FromText("mixin.scs", source);
        var declaration = unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault();

        // A member that rendered to nothing or to several members: the text path has to take the whole declaration,
        // so nothing is built from the graph for this mixin.
        if (declaration is null || declaration.Members.Count() != textMembers.Count)
        {
            unit = CompilationUnit.FromText("mixin.scs",
                RenderDeclaration(template, targetName, arguments, fields, properties, reference.Name));
            declaration = unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault();
            instantiated = new AstNode?[template.Members.Count];
        }

        if (unit.Messages.Count > 0)
            messages.AddRange(unit.Messages);

        if (declaration is null)
        {
            messages.Add(Message.Error($"The declaration of mixin '{reference.Name}' could not be read."));
            return null;
        }

        InsertMembers(declaration, instantiated);

        return declaration;
    }

    // The members the graph can build for this reference, aligned with the template's members; null where the member
    // has no graph or has to take the text path.
    private AstNode?[] InstantiateMembers(MixinTemplateModel template, MixinReference reference, string targetName,
        IReadOnlyList<MixinField>? fields, IReadOnlyList<MixinField>? properties)
    {
        var argumentGraphs = new Dictionary<string, TemplateSyntax>(StringComparer.Ordinal);

        foreach (var (parameter, argument) in ArgumentNodes(template, reference))
            argumentGraphs[parameter.Name] = SyntaxEncoder.Encode(argument);

        var typeArgumentGraphs = new Dictionary<string, TemplateSyntax>(StringComparer.Ordinal);

        for (var index = 0; index < reference.TypeArguments.Count && index < template.TypeParameters.Count; index++)
            typeArgumentGraphs[template.TypeParameters[index]] = SyntaxEncoder.Encode(reference.TypeArguments[index]);

        var instantiator = new MixinInstantiator(
            new MixinInstantiationContext(targetName, template.TypeParameters, argumentGraphs, typeArgumentGraphs,
                fields?.Select(field => new TemplateField(field.Name, field.TypeName)).ToList(), template.Rules,
                properties?.Select(property => new TemplateField(property.Name, property.TypeName)).ToList()));
        var instantiated = new AstNode?[template.Members.Count];

        for (var index = 0; index < template.Members.Count; index++)
        {
            if (template.Members[index].Graph is { } graph && instantiator.TryInstantiate(graph, out var node))
                instantiated[index] = node;
        }

        return instantiated;
    }

    // The members that were built from the graph replace the ones the text path produced, in the order the template
    // declares them.
    private static void InsertMembers(MixinDeclaration declaration, AstNode?[] instantiated)
    {
        if (instantiated.All(node => node is null))
            return;

        var parsed = declaration.Members.ToList();

        foreach (var member in parsed)
            declaration.Children.Remove(member);

        var textIndex = 0;

        foreach (var node in instantiated)
            declaration.Children.Add(node ?? parsed[textIndex++]);
    }

    // The syntax of the argument for each parameter the reference passes: by name, by position when no argument is
    // named. A parameter that takes its default has no node in the reference, so it takes the text path.
    private static IEnumerable<(MixinParameterTemplate Parameter, AstNode Node)> ArgumentNodes(
        MixinTemplateModel template, MixinReference reference)
    {
        var arguments = reference.Arguments.ToList();

        for (var index = 0; index < template.Parameters.Count; index++)
        {
            var parameter = template.Parameters[index];
            var named = arguments.FirstOrDefault(argument => argument.Name == parameter.Name);

            if (named is not null)
            {
                yield return (parameter, named.Value);
                continue;
            }

            if (arguments.All(argument => argument.Name is null) && index < arguments.Count)
                yield return (parameter, arguments[index].Value);
        }
    }

    // The text of the argument for a parameter: by name, by position when no argument is named, or the parameter's own
    // default.
    private static string? ArgumentText(MixinReference reference, int index, MixinParameterTemplate parameter,
        string documentText)
    {
        var arguments = reference.Arguments.ToList();

        var named = arguments.FirstOrDefault(argument => argument.Name == parameter.Name);
        if (named is not null)
            return SourceOf(named.Value, documentText);

        if (arguments.All(argument => argument.Name is null) && index < arguments.Count)
            return SourceOf(arguments[index].Value, documentText);

        // A default stands in the template of the mixin, so it needs no document.
        return parameter.Default.Count > 0 ? MixinTemplateRenderer.Render(parameter.Default) : null;
    }

    // The written type arguments of a generic name, split at the commas that are not inside a nested `<...>`.
    private static IReadOnlyList<string> SplitTypeArguments(string text)
    {
        var arguments = new List<string>();
        var depth = 0;
        var start = 0;

        for (var index = 0; index < text.Length; index++)
        {
            switch (text[index])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    arguments.Add(text[start..index].Trim());
                    start = index + 1;
                    break;
            }
        }

        arguments.Add(text[start..].Trim());
        return arguments;
    }

    // True when a member stands once per member of the target, so the expansion needs the declaration of that type.
    private static bool NeedsFields(IEnumerable<MixinMemberTemplate> members) =>
        members.Any(member => member.Body.OfType<TemplateMemberLoop>()
            .Any(loop => loop.Kind == MixinMemberKindName.Field));

    private static bool NeedsProperties(IEnumerable<MixinMemberTemplate> members) =>
        members.Any(member => member.Body.OfType<TemplateMemberLoop>()
            .Any(loop => loop.Kind == MixinMemberKindName.Property));

    // Writes the declaration the type asked for. The placeholders of the template are filled while it is written, so
    // the code is never searched for them. `members` names the members to render, so the members built from the graph
    // stay out of the text; null renders every member.
    private string RenderDeclaration(MixinTemplateModel template, string targetName,
        IReadOnlyDictionary<string, string> arguments, IReadOnlyList<MixinField>? fields,
        IReadOnlyList<MixinField>? properties, string mixinName, IReadOnlyList<MixinMemberTemplate>? members = null)
    {
        var text = new System.Text.StringBuilder();

        text.Append("mixin ").Append(template.Name).Append('(');

        for (var index = 0; index < template.Parameters.Count; index++)
        {
            if (index > 0)
                text.Append(", ");

            var parameter = template.Parameters[index];

            text.Append(parameter.Name).Append(": ").Append(parameter.Type);

            if (parameter.Default.Count > 0)
                text.Append(" = ").Append(MixinTemplateRenderer.Render(parameter.Default));
        }

        text.Append(')');

        if (template.TargetKinds.Count > 0)
            text.Append(" for ").AppendJoin(", ", template.TargetKinds);

        foreach (var requirement in template.Requirements)
            text.Append(" requires ")
                .Append(ReplaceTypeParameters(requirement, template.TypeParameters, arguments)).Append(';');

        text.AppendLine().AppendLine("{");

        foreach (var annotation in template.Annotations)
            text.Append("    ").AppendLine(annotation);

        if (template.Implementations.Count > 0)
            text.Append("    implements ")
                .AppendJoin(", ", template.Implementations.Select(implementation =>
                    ReplaceTypeParameters(implementation.Replace("SELF", targetName), template.TypeParameters,
                        arguments)))
                .AppendLine(";");

        var context = new RenderContext(targetName, arguments, fields, properties, template.Rules, mixinName, null, null,
            null);

        foreach (var member in members ?? template.Members)
            text.Append("    ").AppendLine(RenderBody(member.Body, context));

        text.Append('}');

        return text.ToString();
    }

    private string RenderBody(IReadOnlyList<TemplateFragment> body, RenderContext context)
    {
        var text = new System.Text.StringBuilder();

        foreach (var fragment in body)
        {
            switch (fragment)
            {
                case TemplateLiteral literal:
                    text.Append(literal.Text);
                    break;
                case TemplateSelf:
                    text.Append(context.Target);
                    break;
                case TemplateArgument argument when context.Arguments.TryGetValue(argument.Parameter, out var value):
                    text.Append(value);
                    break;
                case TemplateMemberLoop loop when loop.Kind == MixinMemberKindName.Field
                                                  && context.Fields is { } fields:
                    for (var index = 0; index < fields.Count; index++)
                    {
                        if (index > 0 && loop.Separator.Length > 0)
                            text.Append(loop.Separator);

                        text.Append(RenderBody(loop.Body, context with { Field = fields[index] }));
                    }

                    break;
                case TemplateMemberLoop loop when loop.Kind == MixinMemberKindName.Property
                                                  && context.Properties is { } properties:
                    for (var index = 0; index < properties.Count; index++)
                    {
                        if (index > 0 && loop.Separator.Length > 0)
                            text.Append(loop.Separator);

                        text.Append(RenderBody(loop.Body, context with { Property = properties[index] }));
                    }

                    break;
                case TemplateMemberName name when name.Kind == MixinMemberKindName.Field
                                                  && context.Field is { } field:
                    text.Append(field.Name);
                    break;
                case TemplateMemberType type when type.Kind == MixinMemberKindName.Field
                                                  && context.Field is { } field:
                    text.Append(field.TypeName);
                    break;
                case TemplateMemberName name when name.Kind == MixinMemberKindName.Property
                                                  && context.Property is { } property:
                    text.Append(property.Name);
                    break;
                case TemplateMemberType type when type.Kind == MixinMemberKindName.Property
                                                  && context.Property is { } property:
                    text.Append(property.TypeName);
                    break;
                case TemplateElementType when (context.Field ?? context.Property) is { } member:
                    text.Append(ArrayElementOf(member.TypeName) ?? member.TypeName);
                    break;
                case TemplateTypeCondition condition
                    when context.Target.StartsWith(condition.Prefix, StringComparison.Ordinal):
                    text.Append(RenderBody(condition.Body, context));
                    break;
                case TemplateRuleCode code:
                    text.Append(RenderRule(code, context));
                    break;
                case TemplateValue:
                    text.Append(context.Value ?? string.Empty);
                    break;
            }
        }

        return text.ToString();
    }

    // The code of the rule that fits the declared type of the member. A rule of an array member repeats per element, so
    // a `$code` inside it applies to the element type.
    private string RenderRule(TemplateRuleCode code, RenderContext context)
    {
        var isProperty = context.Property is not null;
        var member = context.Property ?? context.Field;

        if (member is not { } current)
            return string.Empty;

        var subject = code.Expression.Replace("$field", current.Name).Replace("$property", current.Name);

        if (MixinRuleTemplate.Select(context.Rules, code.Side, current.TypeName) is not { } rule)
        {
            // Without a rule the placeholder would reach the compiler as code and fail far from here. It stands in as
            // an empty text instead, so the message below is the only one the build reports.
            var kind = isProperty ? "property" : "field";
            messages.Add(Message.Error($"Mixin '{context.MixinName}' has no '{code.Side}' rule for the type "
                                       + $"'{current.TypeName}' of {kind} '{current.Name}' on '{context.Target}'."));

            return "\"\"";
        }

        var nested = rule.Types.Contains("*[]") && ArrayElementOf(current.TypeName) is { } element
            ? current with { TypeName = element }
            : current;

        return isProperty
            ? RenderBody(rule.Code, context with { Property = nested, Value = subject })
            : RenderBody(rule.Code, context with { Field = nested, Value = subject });
    }

    // What the expansion needs while it writes a member: the type the mixin is applied to, the text of the arguments,
    // the fields and properties, the rule of the member being written, and the expression a `$code` was written with.
    private sealed record RenderContext(
        string Target,
        IReadOnlyDictionary<string, string> Arguments,
        IReadOnlyList<MixinField>? Fields,
        IReadOnlyList<MixinField>? Properties,
        IReadOnlyList<MixinRuleTemplate> Rules,
        string MixinName,
        MixinField? Field,
        MixinField? Property,
        string? Value);

    // The fields of a type, which a mixin can compare or hash without knowing the type: the targets of `$fields`.
    private static IReadOnlyList<MixinField> FieldsOf(ClassDeclaration type) =>
        type.Children.OfType<VariableStatement>()
            .Select(field => new MixinField(field.Name, field.Type is null ? "" : TypeText(field.Type)))
            .ToList();

    // The properties of a type, which a mixin can read and write without knowing the type: the targets of `$properties`.
    private IReadOnlyList<MixinField> PropertiesOf(ClassDeclaration type)
    {
        var properties = type.Children.OfType<PropertyDeclaration>();

        if (_implementationBlocks.TryGetValue(type.Name, out var blocks))
            properties = properties.Concat(blocks.SelectMany(block => block.Members.OfType<PropertyDeclaration>()));

        var described = properties
            .Select(property => new MixinField(property.Name, property.Type is null ? "" : TypeText(property.Type)))
            .ToList();

        // A referenced type has no property declarations of its own: its public fields are the members a mixin reads as
        // properties, such as the `Item1` of a ValueTuple. A declared class keeps its fields out of `$properties`.
        if (type.FromReference)
        {
            described.AddRange(FieldsOf(type).Where(field => described.All(property => property.Name != field.Name)));
        }

        return described;
    }

    // The declared type of a member as it is written, so a mixin can pick a member by that type.
    private static string TypeText(TypeName type) => type.ToString();

    // The references of an `includes` clause with the mixins that a mixin includes itself spelled out in their place, so
    // `mixin Record includes Equality, Hashing` brings both to every type that includes Record. A visited set stops a
    // cycle between mixins.
    private List<MixinReference> FlattenIncludes(IEnumerable<MixinReference> references)
    {
        var result = new List<MixinReference>();
        var visited = new HashSet<string>(StringComparer.Ordinal);

        void Add(MixinReference reference)
        {
            if (!visited.Add(reference.Name))
                return;

            result.Add(reference);

            if (_mixins.TryGetValue(reference.Name, out var mixin))
            {
                foreach (var nested in mixin.Declaration.Includes)
                    Add(nested);
            }
        }

        foreach (var reference in references)
            Add(reference);

        return result;
    }

    // The fields the type will have once all its mixins are applied: the ones it declares and the ones the mixins of
    // its `includes` clause bring. A mixin body reads them while it is expanded, so they are collected up front.
    private IReadOnlyList<MixinField> PlannedFields(ClassDeclaration type)
    {
        var fields = FieldsOf(type).ToList();

        foreach (var reference in FlattenIncludes(type.Includes))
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

    // The properties the type will have once all its mixins are applied: the ones it declares and the ones the mixins
    // of its `includes` clause bring, including properties a mixin declares inside `implement SELF`.
    private IReadOnlyList<MixinField> PlannedProperties(ClassDeclaration type)
    {
        var properties = PropertiesOf(type).ToList();

        foreach (var reference in FlattenIncludes(type.Includes))
        {
            if (!_mixins.TryGetValue(reference.Name, out var mixin))
                continue;

            var kinds = mixin.Declaration.TargetKinds;

            if (kinds.Count > 0 && !kinds.Contains(KindOf(type)))
                continue;

            foreach (var property in PropertiesOfMixin(mixin.Declaration))
            {
                if (properties.All(existing => existing.Name != property.Name))
                    properties.Add(property.Type is null
                        ? new MixinField(property.Name, "")
                        : new MixinField(property.Name, TypeText(property.Type)));
            }
        }

        return properties;
    }

    private static IEnumerable<PropertyDeclaration> PropertiesOfMixin(MixinDeclaration mixin)
    {
        foreach (var member in mixin.Members)
        {
            if (member is PropertyDeclaration property)
                yield return property;
            else if (member is ImplementationDeclaration block)
            {
                foreach (var inner in block.Members.OfType<PropertyDeclaration>())
                    yield return inner;
            }
        }
    }

    // The element type of an array, or null for anything else.
    private static string? ArrayElementOf(string typeName) =>
        typeName.EndsWith("[]", StringComparison.Ordinal) && !typeName.Contains(',')
            ? typeName[..^2]
            : null;

    private sealed record MixinField(string Name, string TypeName);

    private static string ReplaceTypeParameters(string text, IReadOnlyList<string> typeParameters,
        IReadOnlyDictionary<string, string> arguments)
    {
        if (typeParameters.Count == 0)
        {
            return text;
        }

        var builder = new System.Text.StringBuilder(text.Length);
        var index = 0;

        while (index < text.Length)
        {
            var matched = false;

            if (index == 0 || !MixinSourceText.TextPart(text[index - 1]))
            {
                foreach (var typeParameter in typeParameters)
                {
                    if (index + typeParameter.Length <= text.Length
                        && string.CompareOrdinal(text, index, typeParameter, 0, typeParameter.Length) == 0
                        && (index + typeParameter.Length == text.Length
                            || !MixinSourceText.TextPart(text[index + typeParameter.Length]))
                        && arguments.TryGetValue(typeParameter, out var value))
                    {
                        builder.Append(value);
                        index += typeParameter.Length;
                        matched = true;
                        break;
                    }
                }
            }

            if (!matched)
            {
                builder.Append(text[index]);
                index++;
            }
        }

        return builder.ToString();
    }

    // The place of a node in its document, so a message about an include points at the line it is written on. Null when
    // the node has no span or the document is not known.
    private static TextFilePosition? PositionOf(AstNode node, TextFile? document)
    {
        if (document is null || node.Span is not { } span)
            return null;

        var text = document.Text.ToString();
        var start = Math.Clamp(span.Start, 0, text.Length);
        var line = 0;
        var lineStart = 0;
        for (var i = 0; i < start; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return document.SafePosition(start, Math.Max(0, span.End - span.Start), line, start - lineStart);
    }

    // An error about an include, placed at the include. Without a document the error has no position, as before.
    private static Message AtReference(string text, MixinReference reference, TextFile? document) =>
        PositionOf(reference, document) is { } position
            ? Message.Error(text, position)
            : Message.Error(text);

    // The text a node was written as, or null when it carries no position.
    private static string? SourceOf(AstNode node, string documentText)
    {
        if (node.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
            return null;

        return documentText[span.Start..span.End];
    }

    private sealed record MixinSource(MixinDeclaration Declaration, MixinTemplateModel Template);
}