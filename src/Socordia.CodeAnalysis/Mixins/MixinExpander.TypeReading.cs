using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Mixins;

// Finds and reads the types a mixin names with `of:`, `$hasMemberOf` and `$typeof`.
public sealed partial class MixinExpander
{
    // Every declared type by its short name, with the module it stands in.
    private readonly Dictionary<string, List<(ClassDeclaration Type, string? Module)>> _declaredTypes =
        new(StringComparer.Ordinal);

    private readonly HashSet<ClassDeclaration> _expanding = [];
    private readonly HashSet<ImplementationDeclaration> _expandedBlocks = [];

    private void IndexType(ClassDeclaration type, string? module)
    {
        if (!_declaredTypes.TryGetValue(type.Name, out var declared))
            _declaredTypes[type.Name] = declared = [];

        declared.RemoveAll(entry => entry.Module == module
                                    && entry.Type.TypeParameters.Count == type.TypeParameters.Count);
        declared.Add((type, module));
    }

    // A type of the compilation wins over one of a referenced assembly. Two types of the same origin that fit the name
    // are ambiguous, so the full name has to be written.
    private TypeLookup LookUpType(string name)
    {
        NameText.TryGetTypeArguments(name, out var typeArguments);
        var bare = NameText.WithoutTypeArguments(name);
        var simple = NameText.LastSegment(bare);
        var qualified = bare.Length > simple.Length;

        var declared = _declaredTypes.GetValueOrDefault(simple, [])
            .Where(entry => !qualified || $"{entry.Module}.{simple}" == bare)
            .ToList();

        // The number of type arguments selects among generic types of the same name.
        if (declared.Any(entry => entry.Type.TypeParameters.Count == typeArguments.Count))
            declared = declared.Where(entry => entry.Type.TypeParameters.Count == typeArguments.Count).ToList();

        if (declared.Count > 0)
        {
            return declared.Count == 1
                ? new TypeLookup(declared[0].Type, [])
                : new TypeLookup(null, declared.Select(entry => entry.Module is null ? simple : $"{entry.Module}.{simple}")
                    .Order(StringComparer.Ordinal).ToList());
        }

        var referenced = ReferencedType.FullNamesOf(bare, ReferenceAssemblies, typeArguments.Count);

        return referenced.Count switch
        {
            0 => new TypeLookup(null, []),
            1 => new TypeLookup(ReferencedType.Of(referenced[0], ReferenceAssemblies,
                typeArguments.Count > 0 ? typeArguments : null), []),
            _ => new TypeLookup(null, referenced)
        };
    }

    // `typeArguments` are the ones the type was written with; the members of a declared generic type take them.
    private ReadType ReadTypeMembers(ClassDeclaration type, IReadOnlyList<string> typeArguments) =>
        WithArguments(ReadTypeMembers(type, new HashSet<ClassDeclaration>()), type, typeArguments);

    private static ReadType WithArguments(ReadType read, ClassDeclaration type, IReadOnlyList<string> typeArguments)
    {
        // A referenced type is described with its arguments already.
        if (type.FromReference || type.TypeParameters.Count == 0 || typeArguments.Count != type.TypeParameters.Count)
            return read;

        var arguments = type.TypeParameters.Zip(typeArguments)
            .ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);

        string Bind(string text) => ReplaceTypeParameters(text, type.TypeParameters, arguments);
        MixinField Field(MixinField field) => field with { TypeName = Bind(field.TypeName) };
        MixinLogicMember Member(MixinLogicMember member) => member with { Type = Bind(member.Type) };

        return new ReadType(read.Fields.Select(Field).ToList(), read.Properties.Select(Field).ToList(),
            read.Members.Select(Member).ToList(), read.Parameters.Select(Member).ToList(), read.HasIndexer);
    }

    private ReadType ReadTypeMembers(ClassDeclaration type, HashSet<ClassDeclaration> visited)
    {
        visited.Add(type);

        if (type.FromReference)
        {
            var referencedFields = FieldsOf(type);
            var referencedProperties = PropertiesOf(type);
            var widest = ReferencedType.ConstructorsOf(type.FromReferenceFullName ?? type.Name, ReferenceAssemblies)
                .MaxBy(parameters => parameters.Count);

            return new ReadType(referencedFields, referencedProperties,
                MembersOf(type, referencedFields, referencedProperties, []),
                (widest ?? []).Select(parameter => ParameterMember(parameter.Name, parameter.Type, false)).ToList(),
                type.Children.OfType<IndexerDeclaration>().Any());
        }

        ExpandOnDemand(type);

        var fields = new List<MixinField>();
        var properties = new List<MixinField>();

        foreach (var inheritance in type.Implementations)
        {
            var baseType = LookUpType(inheritance.ToString()).Type;

            if (baseType is null or InterfaceDeclaration || baseType.FromReferenceInterface || visited.Contains(baseType))
                continue;

            NameText.TryGetTypeArguments(inheritance.ToString(), out var baseArguments);
            var inherited = WithArguments(ReadTypeMembers(baseType, visited), baseType, baseArguments);
            var hidden = baseType.Children.OfType<Declaration>()
                .Where(member => member.HasModifier(Modifier.Private))
                .Select(member => member switch
                {
                    VariableStatement field => field.Name,
                    PropertyDeclaration property => property.Name.ToString(),
                    _ => null
                })
                .ToHashSet();

            fields.AddRange(inherited.Fields.Where(field => !hidden.Contains(field.Name)));
            properties.AddRange(inherited.Properties.Where(property => !hidden.Contains(property.Name)));
        }

        // A type that is being expanded has not got all its members yet, so the planned ones stand in.
        var target = new MixinTarget(type);
        var ownFields = _expanding.Contains(type) ? PlannedFields(target, null) : FieldsOf(type);
        var ownProperties = _expanding.Contains(type)
            ? PlannedProperties(target)
            : PropertiesOfBlocks(type);

        Override(fields, ownFields);
        Override(properties, ownProperties);

        return new ReadType(fields, properties, MembersOf(type, ownFields, ownProperties, []),
            ParametersOf(type),
            type.Children.OfType<IndexerDeclaration>().Any()
            || BlocksOf(type.Name).SelectMany(block => block.Members).OfType<IndexerDeclaration>().Any());

        static void Override(List<MixinField> members, IReadOnlyList<MixinField> own)
        {
            members.RemoveAll(member => own.Any(other => other.Name == member.Name));
            members.AddRange(own);
        }
    }

    private IReadOnlyList<MixinField> PropertiesOfBlocks(ClassDeclaration type) =>
        type.Children.OfType<PropertyDeclaration>()
            .Concat(BlocksOf(type.Name).SelectMany(block => block.Members.OfType<PropertyDeclaration>()))
            .Select(property => new MixinField(property.Name, property.Type is null ? "" : TypeText(property.Type),
                IsMutableProperty(property), property.HasModifier(Modifier.Static)))
            .DistinctBy(property => property.Name)
            .ToList();

    // The parameters of the widest constructor: one of the type itself, otherwise the one inherited from its base.
    private IReadOnlyList<MixinLogicMember> ParametersOf(ClassDeclaration type)
    {
        var constructors = type.Children.OfType<ConstructorDefinition>()
            .Concat(BlocksOf(type.Name).SelectMany(block => block.Members.OfType<ConstructorDefinition>()))
            .Select(constructor => constructor.Signature.Parameters.ToList())
            .Where(parameters => parameters.Count != 1 || parameters[0].Type.ToString() != type.Name)
            .ToList();

        if (type.PrimaryParameters.Count > 0)
            constructors.Add(type.PrimaryParameters);

        return constructors.MaxBy(parameters => parameters.Count) is { } widest
            ? widest.Select(parameter => ParameterMember(parameter.Name, parameter.Type.ToString(), parameter.IsMutable))
                .ToList()
            : InheritedMembers(type, [type])
                .Select(member => ParameterMember(member.Name, member.Type, false))
                .ToList();
    }

    private static MixinLogicMember ParameterMember(string name, string type, bool isMutable) =>
        new(name, type, "parameter", false, !isMutable, [], [], IsMutable: isMutable);

    // The mixins of `implement X includes …` add members to X as well.
    private void ExpandBlocksOnDemand(ClassDeclaration type)
    {
        foreach (var block in _collectedBlocks.GetValueOrDefault(type.Name, []).Where(block => block.Includes.Count > 0))
        {
            if (_blockUnits.TryGetValue(block, out var owner))
                ExpandImplementation(block, owner.Document.Text.ToString(), owner.Document);
        }
    }
}
