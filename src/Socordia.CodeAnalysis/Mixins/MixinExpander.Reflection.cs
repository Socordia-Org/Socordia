using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.Mixins.Scripting;

namespace Socordia.CodeAnalysis.Mixins;

// Describes the types of the compilation and of the referenced assemblies for scripts.
public sealed partial class MixinExpander
{
    // The `implement` blocks of every collected unit, so a constructor written in another file is seen.
    private readonly Dictionary<string, List<ImplementationDeclaration>> _collectedBlocks = new(StringComparer.Ordinal);

    // The unit each declared type stands in, and the types whose mixins are applied already.
    private readonly Dictionary<ClassDeclaration, CompilationUnit> _units = new();
    private readonly HashSet<ClassDeclaration> _expanded = [];

    // A script that reads a type needs the members its mixins add, so they are applied first. A type that is being
    // expanded already is read as it stands.
    private void ExpandOnDemand(ClassDeclaration type)
    {
        if (_expanded.Contains(type) || !_units.TryGetValue(type, out var unit))
            return;

        // A tree that was expanded earlier, such as an open document of the editor, is left as it is.
        if (type.Children.Any(child => child.Origin is not null)
            || BlocksOf(type.Name).Any(block => block.Origin is not null
                                                || block.Members.Any(member => member.Origin is not null)))
            return;

        ExpandBlocksOnDemand(type);

        if (type.Includes.Count == 0)
            return;

        var written = _collectedBlocks.GetValueOrDefault(type.Name, []);
        if (!_implementationBlocks.TryGetValue(type.Name, out var blocks))
            _implementationBlocks[type.Name] = blocks = [];

        blocks.AddRange(written.Except(blocks).ToList());
        ExpandType(unit, new MixinTarget(type), unit.Document.Text.ToString());
    }

    private IEnumerable<ImplementationDeclaration> BlocksOf(string typeName) =>
        _collectedBlocks.GetValueOrDefault(typeName, [])
            .Concat(_implementationBlocks.GetValueOrDefault(typeName, []))
            .Distinct();

    private IReadOnlyList<FunctionDefinition> MethodsOf(ClassDeclaration type) =>
    [
        .. type.Children.OfType<FunctionDefinition>(),
        .. BlocksOf(type.Name).SelectMany(block => block.Members.OfType<FunctionDefinition>())
    ];

    private IReadOnlyList<string>? EnumMembersOf(string name)
    {
        var bare = NameText.LastSegment(name);

        return _enums.TryGetValue(bare, out var declared)
            ? declared.Children.OfType<EnumMemberDeclaration>().Select(member => member.Name.ToString()).ToList()
            : _types.ContainsKey(bare) || ScriptTypeNames.IsPrimitive(name)
                ? null
                : ReferencedType.EnumMembersOf(bare, ReferenceAssemblies);
    }

    private ReflectedType? Reflect(string name)
    {
        if (ScriptTypeNames.IsPrimitive(name) || ScriptTypeNames.Normalize(name) is "string" or "object"
            || ScriptTypeNames.ElementOf(name) is not null || EnumMembersOf(name) is not null)
            return null;

        var simple = NameText.LastSegment(name);
        var bare = NameText.WithoutTypeArguments(simple);

        if (_types.TryGetValue(bare, out var declared))
            return ReflectDeclared(name, declared, []);

        var typeArguments = NameText.TryGetTypeArguments(simple, out var arguments) ? arguments : null;

        return ReferencedType.Of(bare, ReferenceAssemblies, typeArguments) is { } referenced
            ? ReflectReferenced(name, referenced)
            : null;
    }

    private ReflectedType ReflectReferenced(string name, ClassDeclaration type)
    {
        var members = type.Children.OfType<VariableStatement>()
            .Select(field => new ReflectedMember(field.Name, field.Type?.ToString() ?? "", field.IsMutable, field.IsMutable))
            .Concat(type.Children.OfType<PropertyDeclaration>().Select(property => new ReflectedMember(property.Name,
                property.Type?.ToString() ?? "", property.Setter is not null, property.Setter is not null)))
            .ToList();
        var constructors = ReferencedType.ConstructorsOf(type.Name, ReferenceAssemblies)
            .Select(parameters => new ReflectedConstructor(
                parameters.Select(parameter => new ReflectedParameter(parameter.Name, parameter.Type)).ToList()))
            .ToList();

        return new ReflectedType(!type.FromReferenceValueType, type.FromReferenceValueType, members, constructors, [],
            HasIndexer: type.Children.OfType<IndexerDeclaration>().Any());
    }

    private ReflectedType ReflectDeclared(string name, ClassDeclaration type, HashSet<ClassDeclaration> visited)
    {
        visited.Add(type);
        ExpandOnDemand(type);

        var members = new List<ReflectedMember>();
        var baseTypes = type.Implementations.Select(implementation => implementation.ToString()).ToList();

        foreach (var baseName in baseTypes)
        {
            var bare = NameText.WithoutTypeArguments(NameText.LastSegment(baseName));

            if (_types.TryGetValue(bare, out var baseType) && baseType is not InterfaceDeclaration
                                                           && !visited.Contains(baseType))
                members.AddRange(ReflectDeclared(baseName, baseType, visited).Members);
        }

        var target = new MixinTarget(type);
        var declarations = type.Children.Concat(BlocksOf(type.Name).SelectMany(block => block.Members)).ToList();
        var hidden = declarations.OfType<VariableStatement>().Where(IsHidden).Select(field => field.Name)
            .Concat(declarations.OfType<PropertyDeclaration>().Where(IsHidden).Select(property => property.Name))
            .ToHashSet(StringComparer.Ordinal);
        var fields = PlannedFields(target, null);
        var properties = PlannedProperties(target);

        bool Visible(MixinField member) =>
            !member.IsStatic && !hidden.Contains(member.Name) && !member.Name.StartsWith("__", StringComparison.Ordinal);

        foreach (var field in fields.Where(Visible))
            Add(new ReflectedMember(field.Name, field.TypeName, field.IsMutable, true));

        foreach (var property in properties.Where(Visible))
        {
            var written = declarations.OfType<PropertyDeclaration>()
                .FirstOrDefault(candidate => candidate.Name == property.Name);
            Add(new ReflectedMember(property.Name, property.TypeName, property.IsMutable,
                property.IsMutable || written?.Getter?.Body is null));
        }

        foreach (var parameter in type.PrimaryParameters)
            Add(new ReflectedMember(parameter.Name, parameter.Type.ToString(), parameter.IsMutable, true));

        return new ReflectedType(type is not StructDeclaration, type is StructDeclaration, members,
            ConstructorsOf(type, declarations), baseTypes,
            Operators: MethodsOf(type).Where(method => method.HasModifier(Modifier.Operator))
                .Select(method => method.Signature.Name.Name).ToList(),
            HasIndexer: declarations.OfType<IndexerDeclaration>().Any());

        void Add(ReflectedMember member)
        {
            members.RemoveAll(existing => existing.Name == member.Name);
            members.Add(member);
        }
    }

    private static bool IsHidden(Declaration member) =>
        member.HasModifier(Modifier.Private) || member.HasModifier(Modifier.Protected);

    // The public constructors of a declared type, written ones and those its mixins added.
    private static IReadOnlyList<ReflectedConstructor> ConstructorsOf(ClassDeclaration type,
        IReadOnlyList<AstNode> declarations)
    {
        var result = declarations.OfType<ConstructorDefinition>()
            .Where(constructor => !IsHidden(constructor))
            .Select(constructor => new ReflectedConstructor(constructor.Signature.Parameters
                .Select(parameter => new ReflectedParameter(parameter.Name, parameter.Type.ToString())).ToList()))
            // A copy constructor takes the type itself and builds nothing from values.
            .Where(constructor => constructor.Parameters.Count != 1 || constructor.Parameters[0].Type != type.Name)
            .ToList();

        if (type.PrimaryParameters.Count > 0)
            result.Add(new ReflectedConstructor(type.PrimaryParameters
                .Select(parameter => new ReflectedParameter(parameter.Name, parameter.Type.ToString())).ToList()));

        return result;
    }

    private IReadOnlyList<ReflectedMethod> DeclaredMethods(string typeName) =>
        _types.TryGetValue(NameText.LastSegment(typeName), out var type)
            ? MethodsOf(type).Select(method => new ReflectedMethod(method.Signature.Name.Name,
                    method.HasModifier(Modifier.Static), method.Signature.ReturnType?.ToString() ?? "none",
                    method.Signature.Parameters
                        .Select(parameter => new ReflectedParameter(parameter.Name, parameter.Type.ToString()))
                        .ToList(), method.HasModifier(Modifier.Operator)))
                .ToList()
            : [];

    private IReadOnlyList<ReflectedEvent> DeclaredEvents(string typeName) =>
        _types.TryGetValue(NameText.LastSegment(typeName), out var type)
            ? type.Children.OfType<EventDeclaration>()
                .Select(@event => new ReflectedEvent(@event.Name, @event.HandlerType.ToString()))
                .ToList()
            : [];

    public IReadOnlyList<string> ScriptMethodNamesFor(string typeName) =>
        DeclaredMethods(typeName).Select(method => method.Name).ToList();

    public IReadOnlyList<string> ScriptEventNamesFor(string typeName) =>
        DeclaredEvents(typeName).Select(@event => @event.Name).ToList();

    // True when a type of the compilation has a member or nested type of that name, whatever its visibility.
    private bool Declares(string typeName, string name) =>
        _types.TryGetValue(NameText.WithoutTypeArguments(NameText.LastSegment(typeName)), out var type)
        && type.Children.Concat(BlocksOf(type.Name).SelectMany(block => block.Members)).Any(member => name == member switch
        {
            VariableStatement field => field.Name,
            PropertyDeclaration property => property.Name.ToString(),
            FunctionDefinition function => function.Signature.Name.Name,
            EventDeclaration @event => @event.Name,
            ClassDeclaration nested => nested.Name,
            EnumDeclaration nested => nested.Name,
            _ => null
        });

    // What a value of a type of the compilation is built from, the list a generated constructor takes.
    private IReadOnlyList<ReflectedParameter> ConstructionMembers(string typeName) =>
        _types.TryGetValue(NameText.WithoutTypeArguments(NameText.LastSegment(typeName)), out var type)
            ? ReadTypeMembers(type, new HashSet<ClassDeclaration>()).Members.Select(member => new ReflectedParameter(member.Name, member.Type)).ToList()
            : [];

    private string? MemberTypeAt(string root, string path)
    {
        var type = root;

        foreach (var segment in path.Split('.'))
        {
            if (Reflect(type)?.Members.FirstOrDefault(member => member.Name == segment) is not { } member)
                return null;

            type = member.Type;
        }

        return type;
    }

    private bool IsAssignable(string from, string to)
    {
        if (ScriptTypeNames.Same(from, to) || ScriptTypeNames.Normalize(to) == "object")
            return true;

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>([from]);

        while (pending.TryDequeue(out var current))
        {
            foreach (var baseType in Reflect(current)?.BaseTypes ?? [])
            {
                if (ScriptTypeNames.Same(baseType, to))
                    return true;

                if (visited.Add(baseType))
                    pending.Enqueue(baseType);
            }
        }

        return false;
    }

    private ReflectedMixin? MixinOf(string typeName, string mixinName)
    {
        if (!_types.TryGetValue(NameText.LastSegment(typeName), out var type)
            || type.Includes.FirstOrDefault(include => include.Name == mixinName) is not { } include)
            return null;

        return new ReflectedMixin(include.TypeArguments.Select(argument => argument.ToString()!).ToList(),
            include.Arguments.Select(argument => argument.Value.ToString()!).ToList());
    }
}
