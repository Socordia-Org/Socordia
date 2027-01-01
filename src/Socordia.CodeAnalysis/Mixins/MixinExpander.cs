using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;

namespace Socordia.CodeAnalysis.Mixins;

// A mixin applied to a type, kept for the compiler: the `where` clauses of a generic mixin are checked after the types
// of the compilation exist, because they need the resolved type arguments.
public sealed record MixinApplication(Declaration Target, MixinReference Reference, MixinDeclaration Mixin);

// A type a mixin is applied to: a class-like declaration, an enum declaration, or the synthetic declaration that
// describes a type of a referenced assembly.
internal sealed record MixinTarget(Declaration Declaration)
{
    public string Name => Declaration switch
    {
        ClassDeclaration type => type.Name,
        EnumDeclaration @enum => @enum.Name,
        UnionDeclaration union => union.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(Declaration))
    };

    public bool IsEnum => Declaration is EnumDeclaration;
    public bool IsUnion => Declaration is UnionDeclaration;

    public bool FromReference => Declaration is ClassDeclaration { FromReference: true };

    public string Kind => Declaration switch
    {
        InterfaceDeclaration => "interface",
        StructDeclaration => "struct",
        EnumDeclaration => "enum",
        UnionDeclaration => "union",
        _ => "class"
    };

    public List<MixinReference> Includes => Declaration switch
    {
        ClassDeclaration type => type.Includes,
        EnumDeclaration @enum => @enum.Includes,
        UnionDeclaration union => union.Includes,
        _ => []
    };
}

// Applies the mixins of an `includes` clause. The declaration of a mixin is parsed again for every type that uses it,
// with `SELF` replaced by that type and the arguments pasted in, so every generated member has its own parent.
public sealed partial class MixinExpander(List<Message> messages)
{
    private readonly Dictionary<string, MixinSource> _mixins = new(StringComparer.Ordinal);

    // The reference of an `includes` clause that is applied to a type, for the constraint check of a generic mixin.
    private readonly List<MixinApplication> _applications = [];

    public IReadOnlyList<MixinApplication> Applications => _applications;

    // The rendered source of every mixin applied to a type of the last expanded unit, in application order.
    private readonly List<GeneratedMixinSource> _generatedSources = [];

    public IReadOnlyList<GeneratedMixinSource> GeneratedSources => _generatedSources;

    // The referenced assemblies of the build, where a type that the compilation does not declare is looked up.
    public IEnumerable<string> ReferenceAssemblies { get; init; } = [];

    // The type declarations of the compilation, so `implement Point includes Equality` can check which kind of type
    // Point is and can reach it for the interfaces and attributes of a mixin.
    private readonly Dictionary<string, ClassDeclaration> _types = new(StringComparer.Ordinal);

    // The enum declarations of the compilation, which mixins can target as well. Enums are not classes in the AST,
    // because their base type is the underlying integer type rather than a base class.
    private readonly Dictionary<string, EnumDeclaration> _enums = new(StringComparer.Ordinal);

    // Union declarations, which mixins can target as well. A union carries its case types or memory fields rather than
    // inheriting from a base class.
    private readonly Dictionary<string, UnionDeclaration> _unions = new(StringComparer.Ordinal);

    // The `implement` blocks of the compilation by their target, so properties declared in one block are seen by a
    // mixin applied through another block. The blocks are read live, so properties generated into them still count.
    private readonly Dictionary<string, List<ImplementationDeclaration>> _implementationBlocks =
        new(StringComparer.Ordinal);

    private readonly Dictionary<ImplementationDeclaration, CompilationUnit> _blockUnits = new();

    // The mixins a unit declares, read as the model the expansion applies.
    public void Collect(CompilationUnit unit)
    {
        var documentText = unit.Document.Text.ToString();

        var module = unit.Declarations.Children.OfType<ModuleDeclaration>().FirstOrDefault()?.Canonicalize();

        foreach (var type in unit.Declarations.Children.OfType<ClassDeclaration>())
        {
            IndexType(type, module);
            _types[type.Name] = type;
            _units[type] = unit;
        }

        foreach (var block in unit.Declarations.Children.OfType<ImplementationDeclaration>())
        {
            var target = NameText.WithoutTypeArguments(NameText.LastSegment(block.Target.ToString()));

            if (!_collectedBlocks.TryGetValue(target, out var blocks))
                _collectedBlocks[target] = blocks = [];

            blocks.Add(block);
            _blockUnits[block] = unit;
        }

        foreach (var @enum in unit.Declarations.Children.OfType<EnumDeclaration>())
            _enums[@enum.Name] = @enum;

        foreach (var union in unit.Declarations.Children.OfType<UnionDeclaration>())
            _unions[union.Name] = union;

        foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>())
        {
            if (mixin.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
                continue;

            _mixins[mixin.Name] = new MixinSource(mixin,
                MixinTemplateModelBuilder.FromDeclaration(mixin, documentText), documentText);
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

        _mixins[template.Name] = new MixinSource(declaration, template, source);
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
        _generatedSources.Clear();

        foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>())
        {
            var targetName = implementation.Target.ToString();
            var name = NameText.LastSegment(targetName);

            if (!_implementationBlocks.TryGetValue(name, out var blocks))
                _implementationBlocks[name] = blocks = [];

            blocks.Add(implementation);
        }

        foreach (var type in unit.Declarations.Children.OfType<ClassDeclaration>().ToList())
            ExpandType(unit, new MixinTarget(type), documentText);

        foreach (var @enum in unit.Declarations.Children.OfType<EnumDeclaration>().ToList())
            ExpandType(unit, new MixinTarget(@enum), documentText);

        foreach (var union in unit.Declarations.Children.OfType<UnionDeclaration>().ToList())
            ExpandType(unit, new MixinTarget(union), documentText);

        // `implement System.Enum includes X;` applies X to every enum declared in the compilation. Each enum gets its
        // own block naming it, and the block that names System.Enum leaves the tree.
        foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>().ToList())
        {
            if (NameText.LastSegment(implementation.Target.ToString()) != "Enum"
                || _types.ContainsKey("Enum") || _enums.ContainsKey("Enum"))
                continue;

            foreach (var @enum in _enums.Keys.ToList())
                unit.Declarations.Children.Add(new ImplementationDeclaration(new SimpleTypeName(@enum), [],
                    implementation.Includes));

            unit.Declarations.Children.Remove(implementation);
        }

        foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>().ToList())
            ExpandImplementation(implementation, documentText, unit.Document);

        if (keepDeclarations)
            return;

        foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>().ToList())
            unit.Declarations.Children.Remove(mixin);
    }

    private void ExpandType(CompilationUnit unit, MixinTarget type, string documentText)
    {
        if (type.Includes.Count == 0
            || type.Declaration is ClassDeclaration declared && !_expanded.Add(declared))
            return;

        if (type.Declaration is ClassDeclaration expanding)
            _expanding.Add(expanding);

        // A member the type declares itself wins over a generated one, so its signatures are collected first.
        var own = type.Declaration.Children.Select(KeyOf).ToHashSet(StringComparer.Ordinal);

        if (_implementationBlocks.TryGetValue(type.Name, out var written))
            own.UnionWith(written.SelectMany(block => block.Members).Select(KeyOf));

        var generated = new Dictionary<string, string>(StringComparer.Ordinal);
        var applied = new List<MixinDeclaration>();
        ImplementationDeclaration? extensions = null;

        // Every field and property the type will have, including the ones its mixins declare, so a generated body that
        // reads them sees all of them, whichever mixin they come from.
        var fields = PlannedFields(type, documentText);
        var properties = PlannedProperties(type);

        foreach (var reference in FlattenIncludes(type.Includes))
        {
            if (Generate(reference, type.Name, type.Kind, fields, properties, documentText, unit.Document, type) is not { } mixins)
                continue;

            var original = mixins.Original;
            applied.Add(original);
            _generatedSources.Add(new GeneratedMixinSource(type.Name, original.Name, mixins.Source));

            if (type.Includes.Contains(reference))
                _applications.Add(new MixinApplication(type.Declaration, reference, original));

            type.Declaration.Attributes.AddRange(mixins.Generated.Attributes);

            if (mixins.Generated.Implementations.Count > 0)
            {
                if (type.IsEnum)
                {
                    messages.Add(Message.Error(
                        $"Mixin '{original.Name}' adds interfaces to enum '{type.Name}', which an enum cannot implement."));
                }
                else if (type.IsUnion)
                {
                    messages.Add(Message.Error(
                        $"Mixin '{original.Name}' adds interfaces to union '{type.Name}', which a union cannot implement."));
                }
                else
                {
                    ((ClassDeclaration)type.Declaration).Implementations.AddRange(mixins.Generated.Implementations);
                }
            }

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

                    // A class written in `implement SELF` is a type nested in the target, not a member of it, so it moves
                    // under the target declaration where the nested-class collection reads it.
                    foreach (var nested in block.Members.OfType<ClassDeclaration>().ToList())
                    {
                        block.Children.Remove(nested);
                        type.Declaration.Children.Add(nested);
                    }

                    if (block.Members.Any())
                    {
                        MarkGenerated(block, source);
                        unit.Declarations.Children.Add(block);

                        if (!_implementationBlocks.TryGetValue(type.Name, out var generatedBlocks))
                            _implementationBlocks[type.Name] = generatedBlocks = [];

                        generatedBlocks.Add(block);
                    }

                    continue;
                }

                if (!Suits(member, original.Name, own, generated))
                    continue;

                MarkGenerated(member, source);

                if (type.IsEnum)
                {
                    if (member is VariableStatement field)
                    {
                        messages.Add(Message.Error(
                            $"Mixin '{original.Name}' adds the field '{field.Name}' to enum '{type.Name}', which an enum cannot have."));
                        continue;
                    }

                    // An enum has no member bodies of its own, so a generated function or property becomes an extension
                    // member through a synthetic implementation block, which the collector handles like a written one.
                    extensions ??= AddExtensionBlock(unit, type.Name, original);
                    extensions.Children.Add(member);

                    if (!_implementationBlocks.TryGetValue(type.Name, out var extensionBlocks))
                        _implementationBlocks[type.Name] = extensionBlocks = [];

                    if (!extensionBlocks.Contains(extensions))
                        extensionBlocks.Add(extensions);
                }
                else
                {
                    type.Declaration.Children.Add(member);
                }
            }
        }

        if (type.Declaration is ClassDeclaration done)
            _expanding.Remove(done);

        CheckRequirements(type, applied, extensions);
    }

    // A generated function or property of an enum target is collected as an extension member, which needs an
    // implementation block naming the enum.
    private static ImplementationDeclaration AddExtensionBlock(CompilationUnit unit, string targetName, AstNode origin)
    {
        var block = new ImplementationDeclaration(new SimpleTypeName(targetName), [])
        {
            Origin = origin
        };

        unit.Declarations.Children.Add(block);
        return block;
    }

    // `implement Point includes Equality;` adds the mixin to a type that is declared elsewhere. Its members join this
    // block; interfaces and attributes need the declaration of the type.
    private void ExpandImplementation(ImplementationDeclaration implementation, string documentText, TextFile document)
    {
        if (implementation.Includes.Count == 0 || !_expandedBlocks.Add(implementation))
            return;

        var targetName = implementation.Target.ToString();

        // `implement Point includes X;` names the type plainly, `implement Shop.Point includes X;` qualifies it. The
        // declaration of the type is known under its own name, so the last segment is used when the whole name misses.
        // The generated code then names the type by its name, not by the path it was written with.
        ClassDeclaration? type = null;
        EnumDeclaration? declaredEnum = null;
        UnionDeclaration? declaredUnion = null;
        if (!_types.TryGetValue(targetName, out type) && !_enums.TryGetValue(targetName, out declaredEnum)
                                                      && !_unions.TryGetValue(targetName, out declaredUnion))
        {
            var lastSegment = NameText.LastSegment(targetName);

            if (_types.TryGetValue(lastSegment, out type))
                targetName = type.Name;
            else if (_enums.TryGetValue(lastSegment, out declaredEnum))
                targetName = declaredEnum.Name;
            else if (_unions.TryGetValue(lastSegment, out declaredUnion))
                targetName = declaredUnion.Name;
        }

        // A type that is not declared in the compilation may come from a referenced assembly. Its fields and properties
        // are then read from the metadata, so a mixin that repeats over them sees the members of that type too.
        // The metadata names a type by its simple name, so the lookup uses the last segment of the written name.
        // The written type arguments stay with the lookup: `ValueTuple<i32, string>` finds ValueTuple`2 with its parameters
        // given those types, so the members the mixin reads carry real types.
        var simpleName = NameText.LastSegment(targetName);
        var bareName = NameText.WithoutTypeArguments(simpleName);
        var typeArguments = NameText.TryGetTypeArguments(simpleName, out var arguments) ? arguments : null;
        type ??= declaredEnum is null && declaredUnion is null
            ? ReferencedType.Of(bareName, ReferenceAssemblies, typeArguments)
            : null;
        var target = type is not null
            ? new MixinTarget(type)
            : declaredEnum is not null
                ? new MixinTarget(declaredEnum)
                : declaredUnion is not null ? new MixinTarget(declaredUnion) : null;

        var own = implementation.Members.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
        var generated = new Dictionary<string, string>(StringComparer.Ordinal);
        var applied = new List<MixinDeclaration>();

        foreach (var reference in FlattenIncludes(implementation.Includes))
        {
            // A type of another assembly has no declaration here, so its kind is checked by the collector once the
            // referenced type is resolved.
            var kind = target is { FromReference: true } ? null : target?.Kind;

            if (Generate(reference, targetName, kind, target is null ? null : FieldsOf(target, documentText),
                    target is null ? null : PropertiesOf(target), documentText, document, target) is not { } mixins)
                continue;

            var original = mixins.Original;
            applied.Add(original);
            _generatedSources.Add(new GeneratedMixinSource(targetName, original.Name, mixins.Source));

            // A type of another assembly has no declaration here, so its kinds are checked when it is resolved.
            if (target is null || target.FromReference)
                implementation.MixinTargets.Add(new MixinTargetKinds(original.Name, original.TargetKinds));

            if (target is not null && implementation.Includes.Contains(reference))
                _applications.Add(new MixinApplication(target.Declaration, reference, original));

            if (mixins.Generated.Implementations.Count > 0 || mixins.Generated.Attributes.Count > 0)
            {
                if (target is null)
                {
                    messages.Add(Message.Error($"Mixin '{original.Name}' adds interfaces or attributes, which need "
                                               + $"the declaration of '{targetName}'."));
                }
                else if (target.IsEnum)
                {
                    target.Declaration.Attributes.AddRange(mixins.Generated.Attributes);

                    if (mixins.Generated.Implementations.Count > 0)
                    {
                        messages.Add(Message.Error(
                            $"Mixin '{original.Name}' adds interfaces to enum '{targetName}', which an enum cannot implement."));
                    }
                }
                else if (target.IsUnion)
                {
                    target.Declaration.Attributes.AddRange(mixins.Generated.Attributes);

                    if (mixins.Generated.Implementations.Count > 0)
                    {
                        messages.Add(Message.Error(
                            $"Mixin '{original.Name}' adds interfaces to union '{targetName}', which a union cannot implement."));
                    }
                }
                else
                {
                    var declaration = (ClassDeclaration)target.Declaration;
                    declaration.Attributes.AddRange(mixins.Generated.Attributes);
                    declaration.Implementations.AddRange(mixins.Generated.Implementations);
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
                                if (target is null)
                                {
                                    messages.Add(Message.Error($"Mixin '{original.Name}' adds the field "
                                                               + $"'{field.Name}', which needs the declaration of "
                                                               + $"'{targetName}'."));
                                }
                                else if (target.IsEnum)
                                {
                                    messages.Add(Message.Error($"Mixin '{original.Name}' adds the field "
                                                               + $"'{field.Name}' to enum '{targetName}', which an enum cannot have."));
                                }
                                else
                                {
                                    target.Declaration.Children.Add(field);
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

                    if (target?.IsEnum == true && member is VariableStatement field)
                    {
                        messages.Add(Message.Error($"Mixin '{original.Name}' adds the field '{field.Name}' to enum "
                                                   + $"'{targetName}', which an enum cannot have."));
                        continue;
                    }

                    implementation.Children.Add(member);
                }
            }
        }

        if (target is not null)
            CheckRequirements(target, applied);
    }

    // A field declared inside `implement SELF` belongs to the declaration of the type: an `implement` block carries
    // members only, and the collector reads the fields of a type from its declaration.
    private void MoveFieldsTo(MixinTarget type, ImplementationDeclaration block, string mixinName)
    {
        foreach (var field in block.Members.OfType<VariableStatement>().ToList())
        {
            block.Children.Remove(field);

            if (type.IsEnum)
            {
                messages.Add(Message.Error($"Mixin '{mixinName}' adds the field '{field.Name}' to enum '{type.Name}', "
                                           + "which an enum cannot have."));
                continue;
            }

            type.Declaration.Children.Add(field);
        }
    }

    // Reports every requirement of the applied mixins the type does not fulfil. The type's own interfaces and the
    // ones a mixin added are both considered, so the order of the `includes` clause does not matter. Member
    // requirements are matched against the members already on the declaration, its implementation blocks and the
    // members generated in this expansion, so one mixin can require what another one adds.
    private void CheckRequirements(MixinTarget type, List<MixinDeclaration> applied,
        ImplementationDeclaration? extensions = null)
    {
        var provided = type.Declaration is ClassDeclaration declaration
            ? declaration.Implementations.Select(name => name.ToString()).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        var members = type.Declaration.Children.ToList();

        if (_implementationBlocks.TryGetValue(type.Name, out var blocks))
        {
            foreach (var block in blocks)
                members.AddRange(block.Children);
        }

        if (extensions is not null)
            members.AddRange(extensions.Children);

        foreach (var mixin in applied)
        {
            foreach (var requirement in mixin.Requirements)
            {
                var name = requirement.ToString();

                // An attribute class is required through the attributes of the type, not its interfaces.
                if (name.EndsWith("Attribute", StringComparison.Ordinal))
                {
                    // `Attribute.Is` takes the short name the declaration writes (`Map`), or the full class name.
                    var shortName = name[..^"Attribute".Length];
                    if (!type.Declaration.Attributes.Any(attribute => attribute.Is(shortName)))
                        messages.Add(Message.Error(
                            $"Mixin '{mixin.Name}' requires '{name}', which '{type.Name}' does not carry."));

                    continue;
                }

                if (provided.Contains(name) || name == type.Name)
                    continue;

                messages.Add(Message.Error(
                    $"Mixin '{mixin.Name}' requires '{name}', which '{type.Name}' does not implement."));
            }

            foreach (var requirement in mixin.MemberRequirements)
            {
                if (HasRequirement(members, requirement, type.Name))
                    continue;

                messages.Add(Message.Error(
                    $"Mixin '{mixin.Name}' requires '{requirement.Text}', which '{type.Name}' does not provide."));
            }
        }
    }

    private static IReadOnlyCollection<string> TargetInterfaces(MixinTarget? target) =>
        target?.Declaration is ClassDeclaration declaration
            ? declaration.Implementations.Select(name => name.ToString()).ToList()
            : [];

    private static IReadOnlyCollection<string> TargetMixins(MixinTarget? target) =>
        target?.Includes.Select(reference => reference.Name).ToList() ?? [];

    private static bool HasRequirement(List<AstNode> members, MixinRequirement requirement, string targetName)
    {
        var type = NormalizeRequirementType(requirement.Type, targetName);

        return requirement.Kind switch
        {
            "field" => members.OfType<VariableStatement>()
                .Any(field => field.Name == requirement.Name
                              && NormalizeRequirementType(field.Type?.ToString() ?? "", targetName) == type),
            "property" => members.OfType<PropertyDeclaration>()
                .Any(property => property.Name == requirement.Name
                                 && NormalizeRequirementType(property.Type?.ToString() ?? "", targetName) == type),
            "function" => members.OfType<FunctionDefinition>()
                .Any(function => Matches(function.Signature, requirement, targetName)),
            "event" => members.OfType<EventDeclaration>()
                .Any(@event => @event.Name == requirement.Name
                               && LastNamePart(NormalizeRequirementType(@event.HandlerType.ToString(), targetName))
                               == LastNamePart(type)),
            _ => false
        };
    }

    // `Self` and `SELF` in a requirement stand for the target type, matching the return type written on a member.
    private static string NormalizeRequirementType(string type, string targetName) =>
        type is "Self" or "SELF" ? targetName : type;

    // `System.EventHandler` and `EventHandler` name the same handler type when the namespace is imported.
    private static string LastNamePart(string type) => type[(type.LastIndexOf('.') + 1)..];

    private static bool Matches(Signature signature, MixinRequirement requirement, string targetName)
    {
        if (signature.Name.Name != requirement.Name)
            return false;

        if (NormalizeRequirementType(signature.ReturnType?.ToString() ?? "", targetName)
            != NormalizeRequirementType(requirement.Type, targetName))
            return false;

        var parameters = signature.Parameters.ToList();

        return parameters.Count == requirement.Parameters.Count
               && parameters.Select(parameter => NormalizeRequirementType(parameter.Type.ToString(), targetName))
                   .SequenceEqual(requirement.Parameters.Select(type => NormalizeRequirementType(type, targetName)),
                       StringComparer.Ordinal);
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

            // A `$rule` block only tells the expander how to write a field; it is no member of the type.
            if (member is MixinRule)
            {
                block.Children.Remove(member);
                continue;
            }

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
            messages.Add(Message.Error(other == mixinName
                ? $"Mixin '{mixinName}' declares {Describe(member)} with the same signature more than once. "
                  + "Is a type argument repeated?"
                : $"Mixin '{mixinName}' and mixin '{other}' both declare {Describe(member)}."));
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
        ClassDeclaration nested => "class " + nested.Name,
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

    // The original mixin declaration and the copy generated for one target, or null after reporting an error.
    private (MixinDeclaration Original, MixinDeclaration Generated, string Source)? Generate(MixinReference reference,
        string targetName, string? kind, IReadOnlyList<MixinField>? fields, IReadOnlyList<MixinField>? properties,
        string documentText, TextFile? document, MixinTarget? target)
    {
        if (!_mixins.TryGetValue(reference.Name, out var mixin))
        {
            messages.Add(AtReference($"Mixin '{reference.Name}' is not known.", reference, document));
            return null;
        }

        if (kind is not null && mixin.Declaration.TargetKinds.Count > 0
                              && !mixin.Declaration.TargetKinds.Contains(kind))
        {
            messages.Add(AtReference($"Mixin '{reference.Name}' cannot be used on {kind} '{targetName}', "
                                     + $"it fits {string.Join(" and ", mixin.Declaration.TargetKinds)}.", reference,
                document));
            return null;
        }

        if (ApplySource(mixin, reference, targetName, fields, properties, documentText, document, target, kind) is not { } generated)
            return null;

        return (mixin.Declaration, generated.Declaration, generated.Source);
    }

    // Reads the template of the mixin for the type that includes it: `SELF` becomes that type, the parameters become the
    // arguments, a `$fields`/`$properties` block stands once per member and `$code` becomes the rule of that member's
    // type. The result is the code the type asked for, parsed like a written declaration.
    private (MixinDeclaration Declaration, string Source)? ApplySource(MixinSource mixin, MixinReference reference, string targetName,
        IReadOnlyList<MixinField>? fields, IReadOnlyList<MixinField>? properties, string documentText,
        TextFile? document, MixinTarget? target, string? targetKind)
    {
        var template = mixin.Template;
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);

        // A variadic mixin takes every argument past its fixed parameters, so only the fixed count is checked for it.
        var fixedCount = template.VariadicTypeParameter ? template.TypeParameters.Count - 1 : template.TypeParameters.Count;

        if (!template.VariadicTypeParameter && reference.TypeArguments.Count > template.TypeParameters.Count)
        {
            messages.Add(AtReference(
                $"Mixin '{reference.Name}' expects {template.TypeParameters.Count} type argument(s), " +
                $"but {reference.TypeArguments.Count} were given.", reference, document));
            return null;
        }

        // The arguments of the variadic type parameter, one per included type, that `$types` loops over.
        var variadicLists = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        for (var index = 0; index < reference.TypeArguments.Count && index < fixedCount; index++)
        {
            var argument = reference.TypeArguments[index];
            arguments[template.TypeParameters[index]] = SourceOf(argument, documentText) ?? argument.ToString();
        }

        // The arguments past the fixed parameters form the variadic list, in written order. Its name is also a plain
        // argument, so a `$TNode` outside the loop reads the list as text.
        if (template.VariadicTypeParameter)
        {
            var variadicName = template.TypeParameters[^1];
            var variadicItems = reference.TypeArguments.Skip(fixedCount)
                .Select(argument => SourceOf(argument, documentText) ?? argument.ToString())
                .ToList();
            variadicLists[variadicName] = variadicItems;
            arguments[variadicName] = string.Join(", ", variadicItems);
        }

        // A type parameter the reference leaves out takes its default. One without a default is an error at the mixin.
        for (var index = reference.TypeArguments.Count; index < template.TypeParameters.Count; index++)
        {
            // The variadic parameter takes an empty list when no argument is written, so it needs no default.
            if (template.VariadicTypeParameter && index == template.TypeParameters.Count - 1)
            {
                variadicLists[template.TypeParameters[index]] = [];
                arguments[template.TypeParameters[index]] = string.Empty;
                continue;
            }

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
                messages.Add(AtReference(
                    $"Mixin '{reference.Name}' needs an argument for parameter '{parameter.Name}'.", reference,
                    document));
                return null;
            }

            if (AllowedValues(parameter.Type) is { } allowed && !allowed.Contains(value))
            {
                messages.Add(AtReference(
                    $"Mixin '{reference.Name}' expects one of {string.Join(", ", allowed)} for parameter "
                    + $"'{parameter.Name}', but got '{value}'.", reference, document));
                return null;
            }

            arguments[parameter.Name] = value;
        }

        // A `$fields`/`$properties` block stands once per member of the target type. Without the declaration of that
        // type there are no members to repeat, so a mixin that reads them is reported instead of generating nothing.
        if (NeedsFields(template.Members) && fields is null)
        {
            messages.Add(AtReference($"Mixin '{reference.Name}' reads the fields of '{targetName}', which needs "
                                     + "the declaration of that type in the same compilation.", reference, document));
            return null;
        }

        if (NeedsProperties(template.Members) && properties is null)
        {
            messages.Add(AtReference($"Mixin '{reference.Name}' reads the properties of '{targetName}', which needs "
                                     + "the declaration of that type in the same compilation.", reference, document));
            return null;
        }

        var logicState = MixinLogicState.FromTarget(target?.Declaration, targetName,
            target?.Kind ?? targetKind ?? "class", arguments,
            fields?.Select(field => (Name: field.Name, Type: field.TypeName, IsMutable: field.IsMutable,
                    IsStatic: field.IsStatic, DefaultValue: field.Initializer))
                .ToList(),
            properties?.Select(property => (Name: property.Name, Type: property.TypeName, IsMutable: property.IsMutable,
                    IsStatic: property.IsStatic))
                .ToList());
        // A message of the mixin's logic is reported where the mixin is applied, the way the other mixin errors are. A
        // condition is evaluated more than once, so the same text is kept once.
        var reported = new HashSet<string>(StringComparer.Ordinal);
        logicState.OnError = message =>
        {
            if (reported.Add("error:" + message))
                messages.Add(AtReference(message, reference, document));
        };
        logicState.OnWarning = message =>
        {
            if (reported.Add("warning:" + message))
                messages.Add(AtWarningAt(message, reference, document));
        };
        logicState.OnReportAt = (message, warning, node) =>
        {
            if (!reported.Add($"{(warning ? "warning" : "error")}:{node.Span?.Start}:{message}"))
                return;

            var position = PositionOf(node, document) ?? PositionOf(reference, document);

            messages.Add(position is null
                ? warning ? Message.Warning(message) : Message.Error(message)
                : warning ? Message.Warning(message, position) : Message.Error(message, position));
        };
        logicState.TypeResolver = LookUpType;
        logicState.TypeReader = ReadTypeMembers;

        if (target?.Declaration is ClassDeclaration declaring)
            logicState.Members.AddRange(MembersOf(declaring, fields ?? [], properties ?? [], []));

        // A member whose graph keeps every placeholder is built directly as syntax nodes. The others (a `$fields` or
        // `$properties` block the parser skipped, a rule without a graph, a placeholder inside a string) take the text
        // path as before.
        var script = ScriptContextOf(template, targetName, target?.Declaration, reference, document, arguments);
        var instantiated = InstantiateMembers(template, reference, targetName, fields, properties, target,
            logicState);
        var textMembers = new List<MixinMemberTemplate>();

        for (var index = 0; index < template.Members.Count; index++)
        {
            if (instantiated[index] is null && !IsQuoteBindingOnly(template.Members[index].Body))
                textMembers.Add(template.Members[index]);
        }

        var source = RenderDeclaration(template, targetName, arguments, fields, properties, reference.Name, logicState,
            textMembers, targetKind, TargetInterfaces(target), TargetMixins(target), variadicLists, script);
        var unit = CompilationUnit.FromText("mixin.scs", source);
        var declaration = unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault();

        // A member that rendered to nothing or to several members: the text path has to take the whole declaration,
        // so nothing is built from the graph for this mixin.
        if (declaration is null || declaration.Members.Count() != textMembers.Count)
        {
            source = RenderDeclaration(template, targetName, arguments, fields, properties, reference.Name, logicState,
                null, targetKind, TargetInterfaces(target), TargetMixins(target), variadicLists, script);
            unit = CompilationUnit.FromText("mixin.scs", source);
            declaration = unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault();
            instantiated = new IReadOnlyList<AstNode>?[template.Members.Count];
        }

        if (unit.Messages.Count > 0)
            messages.AddRange(unit.Messages);

        if (declaration is null)
        {
            messages.Add(AtReference($"The declaration of mixin '{reference.Name}' could not be read.", reference,
                document));
            return null;
        }

        InsertMembers(declaration, instantiated, template.Members);
        NormalizeMutability(declaration, target, targetKind);

        // `source` holds only the members built from text, so the graph-built ones can be inserted as nodes. The
        // preview shows the whole declaration, so it is rendered again with every member of the template.
        var preview = RenderDeclaration(template, targetName, arguments, fields, properties, reference.Name, logicState,
            null, targetKind, TargetInterfaces(target), TargetMixins(target), variadicLists, script);

        return (declaration, preview);
    }

    // A mixin can target both classes and structs, so its members carry `mut` for the struct case. A class member cannot
    // be `mut`, so the modifier is dropped there; a struct keeps it and validation accepts it only in a `mut struct`.
    private static void NormalizeMutability(MixinDeclaration declaration, MixinTarget? target, string? targetKind)
    {
        if (target?.Declaration is StructDeclaration || (target is null && targetKind == "struct"))
            return;

        foreach (var member in declaration.Members)
            StripMutable(member);
    }

    private static void StripMutable(AstNode node)
    {
        if (node is Declaration declaration && declaration.HasModifier(Modifier.Mutable))
            declaration.Modifiers.Remove(Modifier.Mutable);

        foreach (var child in node.Children)
            StripMutable(child);
    }

    // The members the graph can build for this reference, aligned with the template's members; null where the member
    // has no graph or has to take the text path.
    private IReadOnlyList<AstNode>?[] InstantiateMembers(MixinTemplateModel template, MixinReference reference,
        string targetName, IReadOnlyList<MixinField>? fields, IReadOnlyList<MixinField>? properties,
        MixinTarget? target, MixinLogicState logicState)
    {
        // A `$let` or `$const` changes what a later condition reads while the text is written, so such a mixin leaves
        // its conditions to the text path.
        var declaresVariables = template.Members.Any(member => VariableDeclaration.IsMatch(MixinTemplateRenderer.Render(
            [.. member.Body.Where(fragment => fragment is not TemplateQuoteBinding)])));

        var argumentGraphs = new Dictionary<string, TemplateSyntax>(StringComparer.Ordinal);

        foreach (var (parameter, argument) in ArgumentNodes(template, reference))
            argumentGraphs[parameter.Name] = SyntaxEncoder.Encode(argument);

        // A parameter the reference does not pass takes its default. Only a literal default is built here; any other
        // one is left to the text path.
        foreach (var parameter in template.Parameters)
        {
            if (!argumentGraphs.ContainsKey(parameter.Name) && DefaultLiteralOf(parameter) is { } literal)
                argumentGraphs[parameter.Name] = SyntaxEncoder.Encode(literal);
        }

        var typeArgumentGraphs = new Dictionary<string, TemplateSyntax>(StringComparer.Ordinal);

        for (var index = 0; index < reference.TypeArguments.Count && index < template.TypeParameters.Count; index++)
            typeArgumentGraphs[template.TypeParameters[index]] = SyntaxEncoder.Encode(reference.TypeArguments[index]);

        var instantiator = new MixinInstantiator(
            new MixinInstantiationContext(targetName, template.TypeParameters, argumentGraphs, typeArgumentGraphs,
                fields?.Select(field => new TemplateField(field.Name, field.TypeName)).ToList(), template.Rules,
                properties?.Select(property => new TemplateField(property.Name, property.TypeName)).ToList(),
                target?.Kind, TargetInterfaces(target), QuoteGraphsOf(template),
                (condition, member, inProperty) => declaresVariables
                    ? null
                    : TryEvaluate(condition, logicState,
                        inProperty ? null : fields?.FirstOrDefault(field => field.Name == member?.Name),
                        inProperty ? properties?.FirstOrDefault(property => property.Name == member?.Name) : null),
                TargetMixins: TargetMixins(target)));
        var instantiated = new IReadOnlyList<AstNode>?[template.Members.Count];

        for (var index = 0; index < template.Members.Count; index++)
        {
            if (template.Members[index].Graph is { } graph && instantiator.TryInstantiateMembers(graph, out var nodes))
                instantiated[index] = nodes;
        }

        return instantiated;
    }

    private static readonly System.Text.RegularExpressions.Regex VariableDeclaration = new(@"\$(let|const)\b");

    // The value of a condition, or null when it cannot be read; the text path then reports why.
    private static bool? TryEvaluate(string condition, MixinLogicState state, MixinField? field, MixinField? property)
    {
        var saved = ApplyMemberVariables(state, field, property);
        var report = state.OnError;
        var failed = false;
        var reportAt = state.OnReportAt;
        state.OnReportAt = null;
        state.OnError = _ => failed = true;
        var holds = MixinLogic.EvaluateCondition(condition, state);
        state.OnError = report;
        state.OnReportAt = reportAt;
        state.Variables.Clear();

        foreach (var pair in saved)
            state.Variables[pair.Key] = pair.Value;

        return failed ? null : holds;
    }

    // The default of a parameter as a node when it is written as a literal, such as `false` or `5`; otherwise null.
    private static LiteralNode? DefaultLiteralOf(MixinParameterTemplate parameter)
    {
        if (parameter.Default is not [TemplateLiteral text])
            return null;

        var unit = CompilationUnit.FromText("default.scs", "func Default() -> none { return " + text.Text + "; }");

        return unit.Messages.Count == 0
               && unit.Declarations.Children.OfType<FunctionDefinition>().ToList() is [{ Body: { } body }]
               && body.Children.ToList() is [ReturnStatement statement]
            ? statement.Children.FirstOrDefault() as LiteralNode
            : null;
    }

    // The members that were built from the graph replace the ones the text path produced, in the order the template
    // declares them. A member that is only a quote binding renders to nothing, so it takes no parsed member.
    private static void InsertMembers(MixinDeclaration declaration, IReadOnlyList<AstNode>?[] instantiated,
        IReadOnlyList<MixinMemberTemplate> members)
    {
        if (instantiated.All(node => node is null))
            return;

        var parsed = declaration.Members.ToList();

        foreach (var member in parsed)
            declaration.Children.Remove(member);

        var textIndex = 0;

        for (var index = 0; index < instantiated.Length; index++)
        {
            if (instantiated[index] is { } nodes)
            {
                foreach (var node in nodes)
                    declaration.Children.Add(node);
            }
            else if (!IsQuoteBindingOnly(members[index].Body))
                declaration.Children.Add(parsed[textIndex++]);
        }
    }

    private static bool IsQuoteBindingOnly(IReadOnlyList<TemplateFragment> body) =>
        IsScriptQuote(body) || body.Any(fragment => fragment is TemplateQuoteBinding)
        && body.All(fragment => fragment is TemplateQuoteBinding
                             || fragment is TemplateLiteral literal && literal.Text.Trim().Length == 0);

    // The quoted fragments of the mixin by name, in declaration order; a later binding of the same name replaces an
    // earlier one. Nested quotes are collected too.
    private static Dictionary<string, TemplateQuoteBinding> QuoteBindingsOf(MixinTemplateModel template)
    {
        var bindings = new Dictionary<string, TemplateQuoteBinding>(StringComparer.Ordinal);

        foreach (var member in template.Members)
            CollectQuotes(member.Body, bindings);

        return bindings;
    }

    private static void CollectQuotes(IEnumerable<TemplateFragment> body,
        Dictionary<string, TemplateQuoteBinding> bindings)
    {
        foreach (var fragment in body)
        {
            switch (fragment)
            {
                case TemplateQuoteBinding binding:
                    bindings[binding.Name] = binding;
                    CollectQuotes(binding.Body, bindings);
                    break;
                case TemplateMemberLoop loop:
                    CollectQuotes(loop.Body, bindings);
                    break;
                case TemplateTypeCondition condition:
                    CollectQuotes(condition.Body, bindings);
                    break;
            }
        }
    }

    // The quoted fragments the text path splices, by name. They are the quote bindings of every member, so a splice in
    // one member finds a quote bound in another.
    private static Dictionary<string, IReadOnlyList<TemplateFragment>> QuotesOf(MixinTemplateModel template) =>
        QuoteBindingsOf(template).ToDictionary(pair => pair.Key, pair => pair.Value.Body, StringComparer.Ordinal);

    // The quoted fragments that have a graph, by name, for the graph path. A quote without a graph is resolved in text.
    private static Dictionary<string, TemplateSyntax> QuoteGraphsOf(MixinTemplateModel template) =>
        QuoteBindingsOf(template)
            .Where(pair => pair.Value.Graph is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Graph!, StringComparer.Ordinal);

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

        // A `...name` parameter takes every positional argument from its position on, as one comma separated text.
        if (parameter.Type.EndsWith("[]", StringComparison.Ordinal))
        {
            return string.Join(",", arguments.Where(argument => argument.Name is null).Skip(index)
                .Select(argument => SourceOf(argument.Value, documentText)));
        }

        var named = arguments.FirstOrDefault(argument => argument.Name == parameter.Name);
        if (named is not null)
            return SourceOf(named.Value, documentText);

        if (arguments.All(argument => argument.Name is null) && index < arguments.Count)
            return SourceOf(arguments[index].Value, documentText);

        // A default stands in the template of the mixin, so it needs no document.
        return parameter.Default.Count > 0 ? MixinTemplateRenderer.Render(parameter.Default) : null;
    }

    private static readonly string[] AccessModifiers = ["public", "internal", "protected", "private"];

    private static readonly string[] Modifiers =
        [.. AccessModifiers, "static", "abstract", "sealed", "virtual", "override", "async", "extern", "mut", "operator"];

    // The values a parameter of a modifier type takes; null for any other type.
    private static string[]? AllowedValues(string type) => type switch
    {
        "modifier" => Modifiers,
        "accessModifier" => AccessModifiers,
        _ => null
    };

    // True when a member stands once per member of the target, so the expansion needs the declaration of that type.
    private static bool NeedsFields(IEnumerable<MixinMemberTemplate> members) =>
        NeedsLoop(members, MixinMemberKindName.Field, "$fields");

    private static bool NeedsProperties(IEnumerable<MixinMemberTemplate> members) =>
        NeedsLoop(members, MixinMemberKindName.Property, "$properties");

    private static bool NeedsLoop(IEnumerable<MixinMemberTemplate> members, MixinMemberKindName kind,
        string rawKeyword) =>
        members.Any(member => BodyNeedsLoop(member.Body, kind, rawKeyword));

    private static bool BodyNeedsLoop(IEnumerable<TemplateFragment> fragments, MixinMemberKindName kind,
        string rawKeyword) =>
        fragments.Any(fragment => fragment switch
        {
            TemplateMemberLoop loop when loop.Kind == kind => true,
            TemplateMemberLoop loop => BodyNeedsLoop(loop.Body, kind, rawKeyword),
            TemplateTypeCondition condition => BodyNeedsLoop(condition.Body, kind, rawKeyword),
            TemplateQuoteBinding quote => BodyNeedsLoop(quote.Body, kind, rawKeyword),
            TemplateLiteral literal => literal.Text.Contains(rawKeyword, StringComparison.Ordinal),
            _ => false
        });

    // Writes the declaration the type asked for. The placeholders of the template are filled while it is written, so
    // the code is never searched for them. `members` names the members to render, so the members built from the graph
    // stay out of the text; null renders every member.
    private string RenderDeclaration(MixinTemplateModel template, string targetName,
        IReadOnlyDictionary<string, string> arguments, IReadOnlyList<MixinField>? fields,
        IReadOnlyList<MixinField>? properties, string mixinName, MixinLogicState logicState,
        IReadOnlyList<MixinMemberTemplate>? members = null, string? targetKind = null,
        IReadOnlyCollection<string>? targetInterfaces = null, IReadOnlyCollection<string>? targetMixins = null,
        IReadOnlyDictionary<string, List<string>>? variadicLists = null, ScriptContext? script = null)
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
                .Append(ReplaceTypeParameters(requirement, template.TypeParameters, arguments)
                    .Replace("SELF", targetName)).Append(';');

        text.AppendLine().AppendLine("{");

        var context = new RenderContext(targetName, arguments, fields, properties, template.Rules, mixinName, null, null,
            null, logicState, template.Parameters.Select(parameter => parameter.Name).ToList(), template.TypeParameters,
            targetKind, targetInterfaces ?? [], QuotesOf(template), TargetMixins: targetMixins ?? [],
            VariadicLists: variadicLists);
        var parameterNames = template.Parameters.Select(parameter => parameter.Name).ToList();

        foreach (var attribute in template.Attributes)
            text.Append("    ").AppendLine(RenderBody(
                MixinFragmenter.Fragmentize(attribute, parameterNames, typeParameters: template.TypeParameters), context));

        if (template.Implementations.Count > 0)
            text.Append("    implements ")
                .AppendJoin(", ", template.Implementations.Select(implementation =>
                    ReplaceTypeParameters(implementation.Replace("SELF", targetName), template.TypeParameters,
                        arguments)))
                .AppendLine(";");

        foreach (var member in members ?? template.Members)
        {
            if (IsScriptQuote(member.Body))
                continue;

            text.Append("    ").AppendLine(script is not null && IsScriptMember(member.Body)
                ? RunScript(script, member.Body)
                : RenderBody(member.Body, context));
        }

        text.Append('}');

        return text.ToString();
    }

    // A placeholder's value with the transforms written after it, such as `$name|pascal`, applied.
    private static string TransformedArgument(TemplateArgument argument, string value, RenderContext context)
    {
        return argument.Transforms.Length == 0
            ? value
            : MixinLogic.ApplyTransforms(value, argument.Transforms, context.State);
    }

    private string RenderBody(IReadOnlyList<TemplateFragment> body, RenderContext context)
    {
        var text = new System.Text.StringBuilder();

        foreach (var fragment in body)
        {
            switch (fragment)
            {
                // A literal inside a loop can hold a placeholder in the middle of a name, such as `Copy$name`.
                case TemplateLiteral literal when literal.Text.TrimStart().StartsWith('$')
                                                       || literal.Text.Contains('$')
                                                       && (context.SpliceDepth > 0 || context.Field is not null
                                                           || context.Property is not null):
                    var state = context.State;
                    var savedVariables = ApplyMemberVariables(state, context.Field, context.Property);

                    if (literal.Text.TrimStart().StartsWith('$'))
                    {
                        text.Append(MixinLogic.Render(literal.Text, state, code =>
                        {
                            var loopParameters = context.Parameters.Concat(state.Variables.Keys)
                                .Distinct(StringComparer.Ordinal).ToList();
                            var fragments = MixinFragmenter.Fragmentize(code, loopParameters,
                                typeParameters: context.TypeParameters);

                            // Code that stays the same literal cannot be read further; rendering it again would not end.
                            return fragments is [TemplateLiteral same] && same.Text == literal.Text
                                ? same.Text
                                : RenderBody(fragments, context);
                        }));
                    }
                    else
                    {
                        var quotedParameters = context.Parameters.Concat(state.Variables.Keys)
                            .Distinct(StringComparer.Ordinal).ToList();
                        var quoted = MixinFragmenter.Fragmentize(literal.Text, quotedParameters,
                            typeParameters: context.TypeParameters);

                        if (quoted.Count == 1 && quoted[0] is TemplateLiteral unchanged
                                               && unchanged.Text == literal.Text)
                            text.Append(literal.Text);
                        else
                            text.Append(RenderBody(quoted, context));
                    }

                    state.Variables.Clear();
                    foreach (var pair in savedVariables)
                        state.Variables[pair.Key] = pair.Value;
                    break;
                case TemplateLiteral literal:
                    text.Append(literal.Text);
                    break;
                case TemplateQuoteBinding quote:
                    context.Quotes![quote.Name] = quote.Body;
                    break;
                case TemplateSplice splice when context.Quotes!.TryGetValue(splice.Name, out var quoted):
                    if (context.SpliceDepth >= 64)
                    {
                        messages.Add(Message.Error($"Mixin '{context.MixinName}' splices '{splice.Name}' recursively."));
                        break;
                    }

                    text.Append(RenderBody(quoted, context with { SpliceDepth = context.SpliceDepth + 1 }));
                    break;
                case TemplateSplice splice:
                    messages.Add(Message.Error($"Mixin '{context.MixinName}' has no quoted fragment named "
                                               + $"'{splice.Name}' to splice."));
                    break;
                case TemplateSelf:
                    text.Append(context.Target);
                    break;
                case TemplateArgument argument when context.Arguments.TryGetValue(argument.Parameter, out var value):
                    text.Append(TransformedArgument(argument, value, context));
                    break;
                case TemplateArgument argument when context.State.Variables.TryGetValue(argument.Parameter, out var variable):
                    text.Append(TransformedArgument(argument, variable, context));
                    break;
                // `$argN` with an index past the last argument of the attribute is an error at the attribute.
                case TemplateArgument argument when MixinLogic.IsArgumentPlaceholder(argument.Parameter):
                    context.State.OnError?.Invoke($"Attribute argument '{argument.Parameter}' is out of range: the attribute has "
                                                  + $"{context.State.Variables.GetValueOrDefault("argCount", "0")} argument(s).");
                    break;
                // `$fields(of: Type)` and `$properties(of: Type)`: the members of another type, found through the resolver.
                case TemplateMemberLoop loop when loop.Of is not null && loop.Kind == MixinMemberKindName.Field:
                    foreach (var (index, member) in (context.State.ReadOtherType(loop.Of)?.Fields ?? []).Index())
                    {
                        if (index > 0 && loop.Separator.Length > 0)
                            text.Append(loop.Separator);

                        text.Append(RenderBody(loop.Body, context with { Field = member }));
                    }

                    break;
                case TemplateMemberLoop loop when loop.Of is not null && loop.Kind == MixinMemberKindName.Property:
                    foreach (var (index, member) in (context.State.ReadOtherType(loop.Of)?.Properties ?? []).Index())
                    {
                        if (index > 0 && loop.Separator.Length > 0)
                            text.Append(loop.Separator);

                        text.Append(RenderBody(loop.Body, context with { Property = member }));
                    }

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
                case TemplateTypeLoop typeLoop when context.VariadicLists is { } lists
                                                    && lists.TryGetValue(typeLoop.Name, out var types):
                    for (var index = 0; index < types.Count; index++)
                    {
                        if (index > 0 && typeLoop.Separator.Length > 0)
                            text.Append(typeLoop.Separator);

                        text.Append(RenderBody(typeLoop.Body, context with { Value = types[index] }));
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
                case TemplateMemberName name when name.Kind == MixinMemberKindName.Field
                                                  && context.State.Field is { } logicField:
                    text.Append(logicField.Name);
                    break;
                case TemplateMemberType type when type.Kind == MixinMemberKindName.Field
                                                  && context.State.Field is { } logicField:
                    text.Append(logicField.Type);
                    break;
                case TemplateMemberName name when name.Kind == MixinMemberKindName.Property
                                                  && context.State.Property is { } logicProperty:
                    text.Append(logicProperty.Name);
                    break;
                case TemplateMemberType type when type.Kind == MixinMemberKindName.Property
                                                  && context.State.Property is { } logicProperty:
                    text.Append(logicProperty.Type);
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
                    text.Append(NameText.ArrayElementType(member.TypeName) ?? member.TypeName);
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

    // Sets the variables a compile-time expression reads about the member of a loop, and returns the previous ones.
    private static Dictionary<string, string> ApplyMemberVariables(MixinLogicState state, MixinField? field,
        MixinField? property)
    {
        var savedVariables = new Dictionary<string, string>(state.Variables, StringComparer.Ordinal);

        if (field is { } currentField)
        {
            state.Variables["field"] = currentField.Name;
            state.Variables["name"] = currentField.Name;
            state.Variables["outer"] = currentField.Name;
            state.Variables["type"] = currentField.TypeName;
            state.Variables["isMutable"] = currentField.IsMutable.ToString().ToLowerInvariant();
            state.Variables["isReadOnly"] = (!currentField.IsMutable).ToString().ToLowerInvariant();
            state.Variables["isStatic"] = currentField.IsStatic.ToString().ToLowerInvariant();
        }

        if (property is { } currentProperty)
        {
            state.Variables["property"] = currentProperty.Name;
            state.Variables["name"] = currentProperty.Name;
            state.Variables["outer"] = currentProperty.Name;
            state.Variables["type"] = currentProperty.TypeName;
            state.Variables["isMutable"] = currentProperty.IsMutable.ToString().ToLowerInvariant();
            state.Variables["isReadOnly"] = (!currentProperty.IsMutable).ToString().ToLowerInvariant();
            state.Variables["isStatic"] = currentProperty.IsStatic.ToString().ToLowerInvariant();
        }

        return savedVariables;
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

        var rule = MixinRuleTemplate.Select(context.Rules, code.Side, current.TypeName, context.TargetKind,
            context.TargetInterfaces, out var ambiguous, context.TargetMixins);

        if (ambiguous)
            messages.Add(Message.Error($"Mixin '{context.MixinName}' has more than one '{code.Side}' rule that fits the "
                                       + $"type '{current.TypeName}' of {(isProperty ? "property" : "field")} '{current.Name}' on '{context.Target}'."));

        if (rule is not { } selected)
        {
            // Without a rule the placeholder would reach the compiler as code and fail far from here. It stands in as
            // an empty text instead, so the message below is the only one the build reports.
            var kind = isProperty ? "property" : "field";
            messages.Add(Message.Error($"Mixin '{context.MixinName}' has no '{code.Side}' rule for the type "
                                       + $"'{current.TypeName}' of {kind} '{current.Name}' on '{context.Target}'."));

            return "\"\"";
        }

        var nested = selected.Types.Contains("*[]") && NameText.ArrayElementType(current.TypeName) is { } element
            ? current with { TypeName = element }
            : current;

        return isProperty
            ? RenderBody(selected.Code, context with { Property = nested, Value = subject })
            : RenderBody(selected.Code, context with { Field = nested, Value = subject });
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
        string? Value,
        MixinLogicState State,
        IReadOnlyCollection<string> Parameters,
        IReadOnlyCollection<string> TypeParameters,
        string? TargetKind = null,
        IReadOnlyCollection<string>? TargetInterfaces = null,
        Dictionary<string, IReadOnlyList<TemplateFragment>>? Quotes = null,
        int SpliceDepth = 0,
        IReadOnlyCollection<string>? TargetMixins = null,
        // The arguments of the variadic type parameter, which a `$types` loop repeats once each.
        IReadOnlyDictionary<string, List<string>>? VariadicLists = null);

    // The fields of a type, which a mixin can compare or hash without knowing the type: the targets of `$fields`.
    private static IReadOnlyList<MixinField> FieldsOf(MixinTarget type, string? documentText = null) =>
        type.Declaration switch
        {
            ClassDeclaration declaration => FieldsOf(declaration, documentText),
            UnionDeclaration union => union.Children.OfType<VariableStatement>()
                .Select(field => FieldOf(field, documentText))
                .ToList(),
            _ => []
        };

    private static IReadOnlyList<MixinField> FieldsOf(ClassDeclaration type, string? documentText = null) =>
        type.Children.OfType<VariableStatement>()
            .Select(field => FieldOf(field, documentText))
            .ToList();

    private static MixinField FieldOf(VariableStatement field, string? documentText) =>
        new(field.Name, field.Type is null ? "" : TypeText(field.Type),
            field.IsMutable, field.HasModifier(Modifier.Static), InitializerOf(field, documentText));

    private static string? InitializerOf(VariableStatement field, string? documentText) =>
        field.Initializer is EmptyNode
            ? null
            : documentText is null
                ? field.Initializer.SourceText
                : SourceOf(field.Initializer, documentText);

    // The properties of a type, which a mixin can read and write without knowing the type: the targets of `$properties`.
    private IReadOnlyList<MixinField> PropertiesOf(MixinTarget type) => type.Declaration switch
    {
        ClassDeclaration declaration => PropertiesOf(declaration),
        UnionDeclaration union => union.Children.OfType<PropertyDeclaration>()
            .Select(property => new MixinField(property.Name, property.Type is null ? "" : TypeText(property.Type),
                IsMutableProperty(property), property.HasModifier(Modifier.Static)))
            .ToList(),
        _ => []
    };

    private IReadOnlyList<MixinField> PropertiesOf(ClassDeclaration type)
    {
        var properties = type.Children.OfType<PropertyDeclaration>();

        if (_implementationBlocks.TryGetValue(type.Name, out var blocks))
            properties = properties.Concat(blocks.SelectMany(block => block.Members.OfType<PropertyDeclaration>()));

        var described = properties
            .Select(property => new MixinField(property.Name, property.Type is null ? "" : TypeText(property.Type),
                IsMutableProperty(property), property.HasModifier(Modifier.Static)))
            .ToList();

        // A referenced type has no property declarations of its own: its public fields are the members a mixin reads as
        // properties, such as the `Item1` of a ValueTuple. A declared class keeps its fields out of `$properties`.
        if (type.FromReference)
        {
            described.AddRange(FieldsOf(type).Where(field => described.All(property => property.Name != field.Name)));
        }

        return described;
    }

    // The members a `$members` loop repeats over. A base class comes first, so a constructor written from them passes
    // its leading parameters on to the base constructor.
    private List<MixinLogicMember> MembersOf(ClassDeclaration type, IReadOnlyList<MixinField> fields,
        IReadOnlyList<MixinField> properties, HashSet<ClassDeclaration> visited)
    {
        var inherited = visited.Add(type) && type is not StructDeclaration ? InheritedMembers(type, visited) : [];

        var own = fields.Where(field => !field.IsStatic && !field.Name.StartsWith("__", StringComparison.Ordinal))
            .Select(field => Member(field.Name, field.TypeName, "field"))
            .Concat(properties.Where(property => !property.IsStatic && property.IsMutable)
                .Select(property => Member(property.Name, property.TypeName, "property")));

        return inherited.Concat(own).ToList();
    }

    private static MixinLogicMember Member(string name, string type, string kind) =>
        new(name, type, kind, false, false, [], [], IsMutable: true);

    // The parameters of the widest constructor of the base class: a written one, one a `$members` mixin writes for it,
    // or one of a referenced assembly.
    private IEnumerable<MixinLogicMember> InheritedMembers(ClassDeclaration type, HashSet<ClassDeclaration> visited)
    {
        foreach (var inheritance in type.Implementations)
        {
            var name = NameText.WithoutTypeArguments(NameText.LastSegment(inheritance.ToString()));

            if (!_types.TryGetValue(name, out var baseType))
            {
                if (ReferencedType.ConstructorOf(name, ReferenceAssemblies) is { } referenced)
                    return referenced.Select(parameter => Member(parameter.Name, parameter.Type, "inherited"));

                continue;
            }

            if (baseType is InterfaceDeclaration)
                continue;

            NameText.TryGetTypeArguments(NameText.LastSegment(inheritance.ToString()), out var typeArguments);

            MixinLogicMember Inherited(string memberName, string memberType)
            {
                for (var index = 0; index < baseType.TypeParameters.Count && index < (typeArguments?.Count ?? 0); index++)
                {
                    memberType = System.Text.RegularExpressions.Regex.Replace(memberType,
                        $@"\b{baseType.TypeParameters[index]}\b", typeArguments![index]);
                }

                return Member(memberName, memberType, "inherited");
            }

            var constructors = baseType.Children.OfType<ConstructorDefinition>();

            if (_implementationBlocks.TryGetValue(baseType.Name, out var blocks))
                constructors = constructors.Concat(blocks.SelectMany(block => block.Members.OfType<ConstructorDefinition>()));

            var widest = constructors
                .Select(constructor => constructor.Signature.Parameters.ToList())
                .Where(parameters => parameters.Count != 1 || parameters[0].Type.ToString() != baseType.Name)
                .MaxBy(parameters => parameters.Count);

            if (widest is not null)
                return widest.Select(parameter => Inherited(parameter.Name, parameter.Type.ToString()));

            if (!FlattenIncludes(baseType.Includes).Any(reference => reference.Name == "Constructor"))
                return [];

            var target = new MixinTarget(baseType);

            return MembersOf(baseType, PlannedFields(target, null), PlannedProperties(target), visited)
                .Select(member => Inherited(member.Name, member.Type));
        }

        return [];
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

        var written = references.ToList();

        foreach (var reference in written)
            Add(reference);

        return result.Select(reference => written.FirstOrDefault(own => own.Name == reference.Name) ?? reference)
            .ToList();
    }

    // The fields the type will have once all its mixins are applied: the ones it declares and the ones the mixins of
    // its `includes` clause bring. A mixin body reads them while it is expanded, so they are collected up front.
    private IReadOnlyList<MixinField> PlannedFields(MixinTarget type, string? documentText)
    {
        var fields = FieldsOf(type, documentText).ToList();

        foreach (var reference in FlattenIncludes(type.Includes))
        {
            if (!_mixins.TryGetValue(reference.Name, out var mixin))
                continue;

            var kinds = mixin.Declaration.TargetKinds;

            if (kinds.Count > 0 && !kinds.Contains(type.Kind))
                continue;

            foreach (var field in mixin.Declaration.Members.OfType<VariableStatement>())
            {
                if (fields.All(existing => existing.Name != field.Name))
                {
                    var planned = FieldOf(field, mixin.SourceText);
                    fields.Add(planned with { TypeName = WithTypeArguments(planned.TypeName, mixin.Declaration, reference) });
                }
            }
        }

        return fields;
    }

    // The properties the type will have once all its mixins are applied: the ones it declares and the ones the mixins
    // of its `includes` clause bring, including properties a mixin declares inside `implement SELF`.
    private IReadOnlyList<MixinField> PlannedProperties(MixinTarget type)
    {
        var properties = PropertiesOf(type).ToList();

        foreach (var reference in FlattenIncludes(type.Includes))
        {
            if (!_mixins.TryGetValue(reference.Name, out var mixin))
                continue;

            var kinds = mixin.Declaration.TargetKinds;

            if (kinds.Count > 0 && !kinds.Contains(type.Kind))
                continue;

            foreach (var property in PropertiesOfMixin(mixin.Declaration))
            {
                if (properties.All(existing => existing.Name != property.Name))
                    properties.Add(property.Type is null
                        ? new MixinField(property.Name, "", IsMutableProperty(property),
                            property.HasModifier(Modifier.Static))
                        : new MixinField(property.Name,
                            WithTypeArguments(TypeText(property.Type), mixin.Declaration, reference), IsMutableProperty(property),
                            property.HasModifier(Modifier.Static)));
            }
        }

        return properties;
    }

    // The type of a member a mixin brings, with the type parameters of the mixin replaced by the written arguments or
    // their defaults, so `Identity<TId = i32>` brings an `i32`.
    private static string WithTypeArguments(string type, MixinDeclaration mixin, MixinReference reference)
    {
        for (var index = 0; index < mixin.TypeParameters.Count; index++)
        {
            var argument = index < reference.TypeArguments.Count
                ? reference.TypeArguments[index].ToString()
                : index < mixin.TypeParameterDefaults.Count ? mixin.TypeParameterDefaults[index]?.ToString() : null;

            if (argument is not null)
                type = System.Text.RegularExpressions.Regex.Replace(type,
                    $@"\b{mixin.TypeParameters[index]}\b", argument);
        }

        return type;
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

    private static bool IsMutableProperty(PropertyDeclaration property) =>
        property.Setter is not null || property.Getter?.HasModifier(Modifier.Mutable) == true;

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

    // The same position as `AtReference`, for a warning: it does not stop the compilation.
    private static Message AtWarningAt(string text, MixinReference reference, TextFile? document) =>
        PositionOf(reference, document) is { } position
            ? Message.Warning(text, position)
            : Message.Warning(text);

    // The text a node was written as, or null when it carries no position.
    private static string? SourceOf(AstNode node, string documentText)
    {
        if (node.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
            return null;

        return documentText[span.Start..span.End];
    }

    private sealed record MixinSource(MixinDeclaration Declaration, MixinTemplateModel Template, string? SourceText);
}