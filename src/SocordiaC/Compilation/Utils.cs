using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using System.Collections.Immutable;
using System.Reflection;
using System.Text;

namespace SocordiaC.Compilation;

public static partial class Utils
{
    // The primitive type names of the language. `TypeDeducer` carries the same table for its own lookups, so the two
    // cannot drift apart any more: `u8`, `u16`, `u32` and `u64` were missing here, and `i8` was mapped to `Byte`.
    private static System.Collections.Immutable.ImmutableDictionary<string, PrimType> Primities => TypeDeducer.TypenameTable;

    // Primitive names whose type is a struct of the runtime rather than a `PrimType`. `decimal` is written like the
    // others (`let price: decimal = 1.5m;`), but `System.Decimal` carries its own arithmetic, so the compiler maps the
    // name to the runtime type instead of inventing a `PrimType` the backend does not know.
    public static readonly System.Collections.Immutable.ImmutableDictionary<string, string> RuntimePrimities =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decimal"] = "System.Decimal"
        }.ToImmutableDictionary();

    public static TypeDesc? GetTypeFromNode(TypeName node, TypeDef containingType)
    {
        var resolvedType = GetTypeFromNodeImpl(node, containingType);

        if (resolvedType == null)
        {
            node.AddError($"Type '{node}' not found");
        }

        return resolvedType ?? PrimType.Void;
    }

    // The same lookup without reporting a miss, for a place that only tries to read the left side as a type.
    public static TypeDesc? TryGetTypeFromNode(TypeName node, TypeDef containingType) =>
        GetTypeFromNodeImpl(node, containingType);

    // An expression that names a type: plainly (`Box`), qualified (`Lib.Box`) or a primitive (`i32`). Used where a name
    // is read as a type instead of a value, by `Type::member(...)` and by `T[n]`.
    public static TypeDesc? ResolveTypeName(AstNode node, BodyCompilation compilation)
    {
        TypeName? name = node switch
        {
            Identifier identifier => new SimpleTypeName(identifier.Name),
            BinaryOperatorExpression { Operator: "." } qualified => new QualifiedTypeName(qualified),
            _ => null
        };

        if (name is null)
        {
            return null;
        }

        if (name is SimpleTypeName simple && TypeDeducer.TypenameTable.TryGetValue(simple.Name, out var primitive))
        {
            return primitive;
        }

        var containing = compilation.Builder.Method.Definition.DeclaringType;
        var resolved = TryGetTypeFromNode(name, containing);

        // `Box::new(...)` with a `Box` from a referenced library: the name built from the expression has no document
        // of its own, so the imports are asked through the expression's node.
        if (resolved is null && name is SimpleTypeName simpleName
            && FindInReferences(containing.Module, node, simpleName.Name) is { } fromReferences)
        {
            return fromReferences;
        }

        return resolved;
    }

    private static TypeDesc? GetTypeFromNodeImpl(TypeName node, TypeDef containingType)
    {
        if (node is UnitTypeName unitTypeName)
        {
            // The declared unit (`unit cm` is `Cm`) or the one the prefix pass built (`unit kW` is `KiloWatt`).
            var unitType = GetTypeFromNodeImpl(unitTypeName.Unit, containingType) as TypeDef
                           ?? FindPrefixedUnit(unitTypeName, unitTypeName.WrittenUnit,
                               name => containingType.Module.FindType(containingType.Namespace, name)
                                       ?? FindInModuleByName(containingType.Module, name)
                                       ?? FindInReferences(containingType.Module, unitTypeName, name))
                           ?? FindUnitGroup(containingType.Module, unitTypeName, unitTypeName.WrittenUnit);
            if (unitType == null)
            {
                return null;
            }

            if (!unitType.IsUnitType())
            {
                unitTypeName.AddError("Type is not a unit type");
                return null;
            }

            return unitType;
        }

        if (node is SimpleTypeName id)
        {
            var rootTag = ((Scope)node.Root.Tag);
            if (rootTag is not null && rootTag!.TryGetTypeAlias(id.Name, out var alias))
            {
                return GetTypeFromNodeImpl(alias!, containingType);
            }

            if (Primities.TryGetValue(id.Name, out var prim))
            {
                return prim;
            }

            // A primitive the runtime declares as a struct has no `PrimType`: `decimal` is `System.Decimal`, and the
            // language writes it like any other primitive name.
            if (RuntimePrimities.TryGetValue(id.Name, out var runtimeName))
            {
                return containingType.Module.Resolver.FindType(runtimeName);
            }

            var type = containingType.Module.FindType(containingType.Namespace, id.Name)
                       ?? FindInModuleByName(containingType.Module, id.Name)
                       ?? FindInReferences(containingType.Module, node, id.Name);
            if (type != null)
            {
                return type;
            }

            // A unit group name is a type of its own: `let m: mass` is the base unit of the group.
            if (FindUnitGroup(containingType.Module, node, id.Name) is { } group)
            {
                return group;
            }

            if (containingType.Name == id.Name)
            {
                return containingType;
            }
        }
        else if (node is QualifiedTypeName qname)
        {
            if (qname.Type is SimpleTypeName simple)
            {
                var type = containingType.Module.FindType(qname.Namespace, simple.Name);
                if (type != null)
                {
                    return type;
                }

                return containingType.Module.Resolver.FindType(qname.ToString());
            }
        }
        else if (node is DisjunctionTypeName disjunction)
        {
            return DisjunctionTypes.GetOrCreate(disjunction, containingType.Module);
        }
        else if (node is ArrayTypeName arr)
        {
            var elementType = GetTypeFromNodeImpl(arr.ElementType, containingType);
            if (elementType == null)
            {
                return null;
            }

            // `T[]` is a single-dimensional array; `T[,]` and higher need an explicit rank.
            return arr.Dimensions == 1
                ? elementType.CreateArray()
                : new MDArrayType(elementType, arr.Dimensions,
                    System.Collections.Immutable.ImmutableArray<int>.Empty,
                    System.Collections.Immutable.ImmutableArray<int>.Empty,
                    System.Collections.Immutable.ImmutableArray<TypeModifier>.Empty);
        }
        else if (node is PointerTypeName ptr)
        {
            var type = GetTypeFromNodeImpl(ptr.Type, containingType);
            if (type != null)
            {
                return ptr.Kind switch
                {
                    PointerKind.Transient => type.CreatePointer(),
                    PointerKind.Reference => type.CreateByref(),
                    _ => throw new InvalidOperationException("Invalid pointerkind")
                };
            }
        }

        return null;
    }

    // Set once by the driver. Units are created in this namespace, so declared unit names are looked up here.
    public static string RootNamespace { get; set; } = string.Empty;

    // Namespaces of referenced libraries. A unit from a library lives in its namespace, not the current one.
    public static List<string> ReferenceNamespaces { get; } = [];

    // The assemblies the references point at. A wildcard import needs them: which namespaces lie below `System.Text`
    // is only known from the assemblies themselves.
    public static List<string> ReferenceAssemblies { get; } = [];

    private static List<string>? _namespacesOfReferences;
    private static List<(string Group, string Namespace, string Name)>? _unitGroupsOfReferences;
    private static readonly Dictionary<string, string[]> _wildcardNamespaces = new(StringComparer.Ordinal);
    private static readonly object ReferenceLock = new();

    // The driver sets the references for each compilation, so a list cached from an earlier one has to be dropped.
    public static void ForgetReferenceNamespaces()
    {
        lock (ReferenceLock)
        {
            _namespacesOfReferences = null;
            _wildcardNamespaces.Clear();
        }
    }

    // A unit group is read from the types of the references, so its list belongs to the compilation as well.
    public static void ForgetUnitGroups()
    {
        lock (ReferenceLock)
        {
            _unitGroupsOfReferences = null;
        }
    }

    // The unit groups the referenced assemblies declare, read once per compilation: the group name and the type its base
    // unit stands for. The registration is the annotation that `CollectUnitsListener` writes onto that unit.
    private static List<(string Group, string Namespace, string Name)> UnitGroupsOfReferences()
    {
        lock (ReferenceLock)
        {
            if (_unitGroupsOfReferences is not null)
                return _unitGroupsOfReferences;

            List<(string, string, string)> groups = [];

            foreach (var assembly in ReferenceAssemblies)
            {
                try
                {
                    foreach (var type in Assembly.LoadFrom(assembly).GetExportedTypes())
                    {
                        if (type.Namespace is not { Length: > 0 } ns)
                            continue;

                        foreach (var attrib in type.GetCustomAttributesData())
                        {
                            if (attrib.AttributeType is { Namespace: "Socordia.Core.CompilerService", Name: "UnitGroupAttribute" }
                                && attrib.ConstructorArguments is [{ Value: string group }])
                            {
                                groups.Add((group, ns, type.Name));
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    // A library that does not load contributes no groups, but must not stop the compilation.
                }
            }

            return _unitGroupsOfReferences = groups;
        }
    }

    // Every namespace the referenced assemblies declare, read once per compilation.
    private static List<string> NamespacesOfReferences()
    {
        lock (ReferenceLock)
        {
            if (_namespacesOfReferences is not null)
                return _namespacesOfReferences;

            HashSet<string> namespaces = new(StringComparer.Ordinal);

            foreach (var assembly in ReferenceAssemblies)
            {
                try
                {
                    foreach (var type in Assembly.LoadFrom(assembly).GetExportedTypes())
                    {
                        if (type.Namespace is { Length: > 0 } declared)
                            namespaces.Add(declared);
                    }
                }
                catch (Exception)
                {
                    // A library that does not load contributes no namespaces, but must not stop the compilation.
                }
            }

            return _namespacesOfReferences = [.. namespaces];
        }
    }

    // The namespaces below the given one, as the referenced assemblies declare them. `System.Text.*` names
    // `System.Text` itself as well, so its own types need no second import.
    private static string[] WildcardNamespaces(string path)
    {
        lock (ReferenceLock)
        {
            if (_wildcardNamespaces.TryGetValue(path, out var known))
                return known;

            return _wildcardNamespaces[path] = [.. NamespacesOfReferences()
                .Where(ns => ns.StartsWith(path + ".", StringComparison.Ordinal))];
        }
    }

    // The namespaces a node's document reaches through its imports. A wildcard import stands for the namespaces below
    // its path, so the document does not have to list every one of them.
    public static IEnumerable<string> ImportedNamespaces(AstNode node)
    {
        var root = RootBlockOf(node);
        if (root is null)
            return [];

        List<string> namespaces = [];

        foreach (var import in root.Children.OfType<ImportStatement>())
        {
            var path = PathOf(import.Expression);
            if (path.Length == 0)
                continue;

            namespaces.Add(path);

            if (import.Wildcard)
                namespaces.AddRange(WildcardNamespaces(path));
        }

        return namespaces;
    }

    // The namespaces a node can reach a name in: the imports of its document and the references of the compilation.
    public static IEnumerable<string> VisibleNamespaces(AstNode node) =>
        ImportedNamespaces(node).Concat(ReferenceNamespaces).Distinct(StringComparer.Ordinal);

    // The dotted path of the name, as `System.Text` is written in an import.
    private static string PathOf(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        BinaryOperatorExpression { Operator: "." } access => JoinPath(PathOf(access.Left), PathOf(access.Right)),
        _ => string.Empty
    };

    private static string JoinPath(string left, string right) =>
        left.Length == 0 ? right : right.Length == 0 ? left : left + "." + right;

    private static RootBlock? RootBlockOf(AstNode node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is RootBlock root)
                return root;
        }

        return null;
    }

    public static IEnumerable<string> ReferenceNamespacesFor(ModuleDef module) => ReferenceNamespaces;

    // The namespace the document of a node declares, or the root namespace when it declares none. A type a pass
    // creates for a name of the document belongs there, so every use of the name in the document finds it.
    public static string DocumentNamespaceOf(Driver driver, AstNode node) =>
        ModuleNamespaceOf(node) ?? driver.Settings.RootNamespace;

    // A type of another namespace of the same compilation, such as an interface of the base library.
    private static TypeDef? FindInModuleByName(ModuleDef module, string name) =>
        module.TypeDefs.FirstOrDefault(type => type.Name == name);

    // A document that declares a module creates its types in the namespace of the module, not in the root namespace.
    private static TypeDef? FindInModuleNamespace(ModuleDef module, AstNode node, string name)
    {
        var ns = ModuleNamespaceOf(node);

        return ns is null ? null : module.FindType(ns, name);
    }

    // The namespace the document of a node declares, or null when it declares none.
    private static string? ModuleNamespaceOf(AstNode node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is RootBlock root)
                return root.Children.OfType<ModuleDeclaration>().FirstOrDefault()?.Canonicalize();
        }

        return null;
    }

    public static TypeDef? FindInReferencesPublic(ModuleDef module, AstNode node, string name) =>
        FindInReferences(module, node, name);

    // A name that carries a prefix: `kW` is the unit `KiloWatt` the prefix pass built. The caller looks the written
    // name up plainly first, so a declared unit always wins over the one the prefix builds.
    private static TypeDef? FindPrefixedUnit(AstNode node, string unitName, Func<string, TypeDef?> findType)
    {
        if (!UnitPrefixes.TryDecompose(unitName, out var prefix, out var rest))
        {
            return null;
        }

        return findType(UnitPrefixes.PrefixedTypeName(prefix, rest)) is { } type && type.IsUnitType() ? type : null;
    }

    // The type a unit group name stands for: the unit its declaration list starts with. The group is recorded on that
    // unit, so the name works in every module that imports the declaring one.
    private static TypeDef? FindUnitGroup(ModuleDef module, AstNode node, string groupName)
    {
        // A group of this compilation, declared in another document.
        foreach (var type in module.TypeDefs)
        {
            if (type.IsUnitType() && type.StandsForUnitGroup(groupName))
            {
                return type;
            }
        }

        // A group of a referenced library, in a namespace the node can reach.
        foreach (var (group, ns, name) in UnitGroupsOfReferences())
        {
            if (group == groupName && VisibleNamespaces(node).Contains(ns)
                && module.Resolver.FindType($"{ns}.{name}") is TypeDef type)
            {
                return type;
            }
        }

        return null;
    }

    // The type a unit type name stands for: the canonical name a written composite already built (`Cm2`), a unit the
    // prefix pass built from the written name (`KiloWatt` for `kW`), or the base unit a group name stands for.
    private static TypeDef? FindUnitType(ModuleDef module, AstNode node, string name, string writtenName) =>
        FindSimpleType(module, node, name)
        ?? FindPrefixedUnit(node, writtenName, candidate => FindSimpleType(module, node, candidate))
        ?? FindUnitGroup(module, node, writtenName);

    // A type of the module or of a reference, looked up the way a type name is looked up at this point: in the root
    // namespace, in the namespace of the document, anywhere in the module, then in the imported references.
    private static TypeDef? FindSimpleType(ModuleDef module, AstNode node, string name)
    {
        name = ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(name));

        return module.FindType(RootNamespace, name)
               ?? FindInModuleNamespace(module, node, name)
               ?? FindInModuleByName(module, name)
               ?? FindInReferences(module, node, name);
    }

    private static TypeDef? FindInReferences(ModuleDef module, AstNode node, string name)
    {
        foreach (var ns in VisibleNamespaces(node))
        {
            // FindType only searches the module being built; a referenced type is found through the resolver.
            var type = module.Resolver.FindType($"{ns}.{name}");
            if (type is TypeDef def)
            {
                return def;
            }
        }

        return null;
    }

    public static TypeDesc? GetTypeFromNode(TypeName node, ModuleDef module)
    {
        if (node is NoTypeName)
        {
            return null;
        }

        if (node is DisjunctionTypeName disjunction)
        {
            return DisjunctionTypes.GetOrCreate(disjunction, module);
        }

        if (node is SimpleTypeName id)
        {
            if (Primities.TryGetValue(id.Name, out var prim))
            {
                return prim;
            }

            // `decimal` is a primitive name whose type is a struct of the runtime.
            if (RuntimePrimities.TryGetValue(id.Name, out var runtimeName))
            {
                return module.Resolver.FindType(runtimeName);
            }
        }

        if (node is SimpleTypeName declared)
        {
            // Units are created with ToPascalCase, so the name is looked up the same way.
            if (FindSimpleType(module, node, declared.Name) is { } declaredType)
            {
                return declaredType;
            }

            // A unit group name is a type of its own: `let m: mass` is the base unit of the group.
            if (FindUnitGroup(module, node, declared.Name) is { } group)
            {
                return group;
            }
        }

        if (node is UnitTypeName unitTypeName)
        {
            // `unit cm*cm` is the composite type the collector declared as `Cm2`; `unit kW` is the prefixed type the
            // prefix pass built as `KiloWatt`.
            return FindUnitType(module, unitTypeName, unitTypeName.Unit.Name, unitTypeName.WrittenUnit)
                   ?? throw new Exception($"cannot get type {node} from node");
        }

        if (node is QualifiedTypeName qname)
        {
            if (qname.Type is SimpleTypeName simple)
            {
                var type = module.FindType(qname.Namespace, simple.Name);
                if (type != null)
                {
                    return type;
                }

                return module.Resolver.FindType(qname.ToString()) as TypeDef;
            }
        }

        throw new Exception($"cannot get type {node} from node");
    }

    public static void CreateInstanceFields(TypeDef type, Declaration declaration)
    {
        foreach (var field in declaration.Children.OfType<VariableStatement>())
        {
            var attributes = System.Reflection.FieldAttributes.Public;

            if (field.HasModifier(Modifier.Static))
            {
                attributes |= System.Reflection.FieldAttributes.Static;
            }

            var fieldType = GetFieldType(field, type);
            type.CreateField(field.Name, fieldType, attributes);
        }
    }

    // A field needs a type, because there is no initializer to deduce one from at this point.
    private static TypeDesc GetFieldType(VariableStatement field, TypeDef type)
    {
        if (field.Type is NoTypeName)
        {
            field.AddError($"Field '{field.Name}' needs a type");
            return PrimType.Void;
        }

        return GetTypeFromNode(field.Type, type);
    }

    public static TypeAttributes GetTypeModifiers(Declaration node)
    {
        var attrs = TypeAttributes.Public | TypeAttributes.BeforeFieldInit;

        foreach (var modifier in node.Modifiers)
        {
            attrs |= modifier switch
            {
                Modifier.Static => TypeAttributes.Sealed | TypeAttributes.Abstract,
                Modifier.Internal => TypeAttributes.NotPublic,
                Modifier.Public => TypeAttributes.Public,
                _ => throw new NotImplementedException()
            };
        }

        if (node.Modifiers.Contains(Modifier.Private) || node.Modifiers.Contains(Modifier.Internal))
        {
            attrs &= ~TypeAttributes.Public;
        }

        return attrs;
    }

    public static object? GetLiteralValue(AstNode? node)
    {
        if (node is LiteralNode lit)
        {
            return lit.Value;
        }

        return null;
    }

    public static bool IsUnitType(this TypeDef type)
    {
        var attribs = type.GetCustomAttribs();

        return attribs.Any(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "MeasureAttribute" });
    }

    // Whether a prefix may be put on this unit: its group is `prefixed`, which the listener emits as an annotation, so
    // the answer also holds for a unit of a referenced library.
    public static bool AcceptsUnitPrefixes(this TypeDef type) =>
        type.GetCustomAttribs().Any(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "PrefixedAttribute" });

    // Whether the type is the base unit of a unit group with this name. The name travels as an annotation, so the group
    // name is a type name in any module that imports the one that declared it.
    public static bool StandsForUnitGroup(this TypeDef type, string groupName) =>
        type.GetCustomAttribs().Any(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "UnitGroupAttribute" }
                                           && a.Args is [string name] && name == groupName);

    public static FieldAttributes GetFieldModifiers(ParameterDeclaration parameter)
    {
        return FieldAttributes.Public | FieldAttributes.InitOnly;
    }

    public static void EmitAnnotation(Annotation annotation, ModuleEntity entity, AstNode reportTo)
    {
        AppendAttributeToName();

        var type = GetTypeFromNode(annotation.Name, entity.Module);
        if (type == null)
        {
            // The annotation is held in the declaration's properties, not among its children, so an error on the
            // annotation itself would never reach the message list: it goes on the declaration.
            reportTo.AddError($"Attribute type '{annotation.Name}' not found");
            return;
        }

        var ctor = type.FindMethod(".ctor");

        var attrib = new CustomAttrib(ctor);
        entity.GetCustomAttribs(false).Add(attrib);
        return;

        void AppendAttributeToName()
        {
            if (LastNameSegment(annotation) is SimpleTypeName simple && !simple.Name.EndsWith("Attribute"))
            {
                simple.Name += "Attribute";
            }
        }
    }

    public static void EmitAnnotations(Declaration declaration, ModuleEntity entity, bool isModuleInitializerTarget = false)
    {
        foreach (var annotation in declaration.Annotations)
        {
            // `@ModuleInitializer` names an attribute of the runtime, which the compilation's scope does not hold, so
            // the emitter would fail to resolve it by name. CollectFunctionsListener attaches it instead, and reports
            // it anywhere else, where nothing would call the declaration.
            if (IsModuleInitializer(annotation))
            {
                if (isModuleInitializerTarget)
                {
                    continue;
                }

                // The annotation is held in the declaration's properties, not among its children, so an error on the
                // annotation itself would never reach the message list: it goes on the declaration.
                declaration.AddError("`@ModuleInitializer` belongs on a free function.");
                continue;
            }

            EmitAnnotation(annotation, entity, declaration);
        }
    }

    // Whether the annotation is `@ModuleInitializer`, with or without the `Attribute` suffix and namespace.
    public static bool IsModuleInitializer(Annotation annotation)
    {
        return annotation.Is("ModuleInitializer");
    }

    // The last segment of an annotation's name: a simple name holds its text in a property, a qualified name keeps
    // its segments as children, and there the last one is the attribute's own name.
    private static AstNode LastNameSegment(Annotation annotation)
    {
        return annotation.Name is QualifiedTypeName { Children.Count: > 0 } qualified
            ? qualified.Children.Last!
            : annotation.Name;
    }

    public static string GenerateIdentifier()
    {
        var sb = new StringBuilder();
        sb.Append("<tmp>_");

        const string ALPHABET = "abcdefhijklmnopqrstABCDEFGHIJKLMNOPQRSTUVWXYZ&%$";
        var random = new Random();

        for (var i = 0; i < random.Next(5, 9); i++)
        {
            sb.Append(ALPHABET[random.Next(ALPHABET.Length)]);
        }

        return sb.ToString();
    }
}
