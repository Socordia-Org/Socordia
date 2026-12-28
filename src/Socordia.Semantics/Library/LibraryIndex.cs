using System.Reflection;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Types;
using ClrType = System.Type;

namespace Socordia.Semantics.Library;

/// <summary>
/// The reflection index of the core libraries, the base library and the project's referenced libraries. Assemblies are
/// read once and kept for the lifetime of the process; the index is the shared source of library types and members for
/// the semantics, the compiler and the language server.
/// </summary>
public static class LibraryIndex
{
    private sealed record IndexedNamespaceType(string Name, Assembly Assembly, string? AssemblyPath);

    private static readonly Dictionary<string, HashSet<IndexedNamespaceType>> NamespaceTypeNames = new(StringComparer.Ordinal);
    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly HashSet<string> IndexedAssemblies = new(Paths);
    private static readonly HashSet<Assembly> CoreAssemblies = [];
    private static readonly HashSet<string> CoreAssemblyPaths = new(Paths);
    private static readonly Dictionary<string, List<ClrType>> TypesByName = new(StringComparer.Ordinal);
    private static readonly Dictionary<ClrType, LibraryMembers> MembersByType = new();
    private static readonly List<LibraryMixinInfo> Mixins = [];
    private static readonly List<LibraryUnitInfo> Units = [];
    private static readonly object IndexLock = new();
    private static bool _coreIndexed;

    /// <summary>
    /// Gets the path of the base library every document references without an import. Defaults to the copy beside the
    /// running program; a host with a different layout configures it once at start-up.
    /// </summary>
    public static string BaseLibraryPath { get; private set; } =
        Path.Combine(AppContext.BaseDirectory, "Socordia.Base.dll");

    /// <summary>
    /// Sets the path of the base library used for implicit references.
    /// </summary>
    /// <param name="path">The path of the base library assembly.</param>
    public static void ConfigureBaseLibrary(string path) => BaseLibraryPath = path;

    /// <summary>
    /// Clears the index. Used by tests that index a different set of libraries.
    /// </summary>
    public static void Reset()
    {
        lock (IndexLock)
        {
            NamespaceTypeNames.Clear();
            IndexedAssemblies.Clear();
            CoreAssemblies.Clear();
            CoreAssemblyPaths.Clear();
            _coreIndexed = false;
            TypesByName.Clear();
            MembersByType.Clear();
            Mixins.Clear();
            Units.Clear();
        }
    }

    /// <summary>
    /// Gets the mixins the core libraries and the project's libraries declare. With <paramref name="includeImplicit"/>
    /// false only mixins of the project's own assemblies are returned, which is what the editor's legacy completion
    /// path asks for.
    /// </summary>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    /// <param name="includeImplicit">Whether the core and base libraries are included.</param>
    public static IReadOnlyList<LibraryMixinInfo> MixinTypes(IEnumerable<string> projectAssemblies,
        bool includeImplicit = true)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var visible = VisibleAssemblies(requested, includeImplicit);
            return FromAssemblies(Mixins, visible);
        }
    }

    /// <summary>
    /// Gets the unit types and unit groups the core libraries and the project's libraries declare.
    /// </summary>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    /// <param name="includeImplicit">Whether the core and base libraries are included.</param>
    public static IReadOnlyList<LibraryUnitInfo> UnitTypes(IEnumerable<string> projectAssemblies,
        bool includeImplicit = true)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var visible = VisibleAssemblies(requested, includeImplicit);
            return FromAssemblies(Units, visible);
        }
    }

    private static List<T> FromAssemblies<T>(List<T> items, HashSet<string> assemblies) where T : notnull =>
        items.Where(item => item switch
        {
            LibraryMixinInfo mixin => Matches(mixin.AssemblyPath, assemblies),
            LibraryUnitInfo unit => Matches(unit.AssemblyPath, assemblies),
            _ => false
        }).ToList();

    private static bool Matches(string? assemblyPath, HashSet<string> assemblies)
    {
        var normalized = NormalizePath(assemblyPath);
        return normalized is not null && assemblies.Contains(normalized);
    }

    private static string? NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception)
        {
            // An invalid path cannot match a loaded assembly.
            return null;
        }
    }

    private static HashSet<string> VisibleAssemblies(IEnumerable<string> projectAssemblies, bool includeImplicit = true)
    {
        var visible = new HashSet<string>(Paths);

        if (includeImplicit)
        {
            foreach (var path in CoreAssemblyPaths)
                visible.Add(path);

            if (NormalizePath(BaseLibraryPath) is { } basePath)
                visible.Add(basePath);
        }

        foreach (var path in projectAssemblies)
        {
            if (NormalizePath(path) is { } normalized)
                visible.Add(normalized);
        }

        return visible;
    }

    private static bool IsVisible(ClrType type, HashSet<string> visible, bool includeImplicit = true) =>
        (includeImplicit && CoreAssemblies.Contains(type.Assembly)) || Matches(type.Assembly.Location, visible);

    private static bool IsVisible(IndexedNamespaceType entry, HashSet<string> visible, bool includeImplicit = true) =>
        (includeImplicit && CoreAssemblies.Contains(entry.Assembly)) || Matches(entry.AssemblyPath, visible);

    private static List<ClrType> VisibleTypesNamedLocked(string typeName, IReadOnlyList<string> requested)
    {
        var (simple, @namespace) = TypeNameSyntax.SplitQualifiedName(typeName);
        if (!TypesByName.TryGetValue(IndexedTypeName(simple), out var types))
            return [];

        var visible = VisibleAssemblies(requested);
        return types
            .Where(type => IsVisible(type, visible) && (@namespace is null || type.Namespace == @namespace))
            .ToList();
    }

    private static ClrType? SelectType(List<ClrType> types)
    {
        if (types.Count == 0)
            return null;

        // Several libraries can declare a type with the same simple name, and an internal type of the runtime may be
        // indexed first. The public type of a namespace the user can name is the one whose members are offered.
        return types.FirstOrDefault(type => type.IsPublic && type.Namespace?.StartsWith("Internal", StringComparison.Ordinal) != true)
               ?? types[0];
    }

    /// <summary>
    /// Gets the namespaces that declare a public type with this simple name, in the core libraries and in the
    /// libraries the document's project reaches. Only assemblies not yet indexed are read.
    /// </summary>
    /// <param name="typeName">The simple or qualified type name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IEnumerable<string> NamespacesDeclaring(string typeName, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        var arity = TypeNameSyntax.ArityOf(typeName);
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var types = VisibleTypesNamedLocked(typeName, requested);
            if (arity is { } count)
                types = types.Where(type => type.IsGenericTypeDefinition && type.GetGenericArguments().Length == count).ToList();
            else if (types.Any(type => !type.IsGenericTypeDefinition))
                types = types.Where(type => !type.IsGenericTypeDefinition).ToList();

            return types
                .Select(type => type.Namespace!)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
    }

    /// <summary>
    /// Gets the namespaces the core libraries and the project's libraries declare, for import completion. The index is
    /// shared with the type-name lookup, so each assembly is read only once.
    /// </summary>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IEnumerable<string> KnownNamespaces(IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var visible = VisibleAssemblies(requested);
            return NamespaceTypeNames
                .Where(pair => pair.Value.Any(entry => IsVisible(entry, visible)))
                .Select(pair => pair.Key)
                .ToList();
        }
    }

    private static void IndexCoreAssemblies()
    {
        if (!_coreIndexed)
        {
            _coreIndexed = true;

            // Console, Path and File live outside CoreLib, so their assemblies are listed with it.
            foreach (var assembly in new[]
                     {
                         typeof(int).Assembly, typeof(MacroLibAttribute).Assembly, typeof(List<>).Assembly,
                         typeof(Console).Assembly, typeof(System.IO.File).Assembly
                     }.DistinctBy(candidate => candidate.FullName))
            {
                CoreAssemblies.Add(assembly);
                if (NormalizePath(assembly.Location) is { } location)
                    CoreAssemblyPaths.Add(location);

                if (IndexedAssemblies.Add(assembly.FullName ?? assembly.GetName().Name!))
                    IndexLoaded(assembly);
            }
        }

        // The base library is available to every document without a reference, so its types and members are part of
        // the index even when no project assembly is passed.
        if (File.Exists(BaseLibraryPath))
            IndexAssembly(BaseLibraryPath);
    }

    private static void IndexAssembly(string path)
    {
        var normalized = NormalizePath(path);
        if (normalized is null || !IndexedAssemblies.Add(normalized))
            return;

        try
        {
            var assembly = Assembly.LoadFrom(normalized);
            IndexLoaded(assembly, normalized);
        }
        catch (Exception)
        {
            // A library that does not load contributes no names, but must not stop the lookup.
        }
    }

    private static void IndexLoaded(Assembly assembly, string? assemblyPath = null)
    {
        var normalizedPath = NormalizePath(assemblyPath ?? assembly.Location);

        foreach (var type in assembly.GetExportedTypes())
        {
            if (type.Namespace is null)
                continue;

            // Generic types carry an arity suffix, such as List`1. The lookup uses the name without it.
            var name = TypeNameSyntax.StripArity(type.Name);

            if (!NamespaceTypeNames.TryGetValue(type.Namespace, out var typeNames))
                NamespaceTypeNames[type.Namespace] = typeNames = new HashSet<IndexedNamespaceType>();

            typeNames.Add(new IndexedNamespaceType(name, assembly, normalizedPath));
            if (name.EndsWith("Attribute", StringComparison.Ordinal) && name.Length > "Attribute".Length)
                typeNames.Add(new IndexedNamespaceType(name[..^"Attribute".Length], assembly, normalizedPath));

            if (!TypesByName.TryGetValue(name, out var types))
                TypesByName[name] = types = [];
            types.Add(type);

            IndexMetadata(type, normalizedPath ?? string.Empty);
        }
    }

    private static void IndexMetadata(ClrType type, string assemblyPath)
    {
        try
        {
            var attributes = type.GetCustomAttributesData();

            var mixin = attributes.FirstOrDefault(attribute =>
                attribute.AttributeType.FullName == "Socordia.Core.CompilerService.MixinAttribute");
            if (mixin is not null)
            {
                var kinds = mixin.ConstructorArguments.Count > 0 &&
                            mixin.ConstructorArguments[0].Value is int value
                    ? (MixinKinds)value
                    : MixinKinds.Any;
                var template = MixinTemplateOf(type);
                Mixins.Add(new LibraryMixinInfo(template?.Name ?? type.Name, type.Namespace, kinds, template,
                    assemblyPath));
            }

            if (attributes.Any(attribute =>
                    attribute.AttributeType.FullName == "Socordia.Core.CompilerService.MeasureAttribute"))
            {
                var name = type.GetField("Name", BindingFlags.Public | BindingFlags.Static)
                    ?.GetRawConstantValue() as string ?? type.Name;
                Units.Add(new LibraryUnitInfo(name, type.Namespace, false, $"unit {name}", assemblyPath));
            }
        }
        catch (Exception)
        {
            // A type whose metadata cannot be read contributes nothing, but must not stop the lookup.
        }
    }

    private static MixinTemplate? MixinTemplateOf(ClrType type)
    {
        try
        {
            return type.GetMethod("Describe", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null)
                ?.Invoke(null, null) as MixinTemplate;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void EnsureIndexed(IEnumerable<string> projectAssemblies)
    {
        IndexCoreAssemblies();

        foreach (var path in projectAssemblies)
            IndexAssembly(path);
    }

    /// <summary>
    /// Checks whether the core libraries or the libraries of the project declare a public type with that simple name.
    /// </summary>
    /// <param name="typeName">The simple or qualified type name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static bool DeclaresType(string typeName, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            return VisibleTypesNamedLocked(typeName, requested).Count > 0;
        }
    }

    /// <summary>
    /// Gets the public library types with this simple name (the name without an arity suffix).
    /// </summary>
    /// <param name="typeName">The simple or qualified type name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IReadOnlyList<ClrType> LibraryTypesNamed(string typeName, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            return VisibleTypesNamedLocked(typeName, requested);
        }
    }

    /// <summary>
    /// Gets the library type a name stands for: the public type of a namespace the user can name, which need not be
    /// the first one indexed. <see langword="null"/> when no known library declares it.
    /// </summary>
    /// <param name="typeName">The simple or qualified type name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static ClrType? LibraryTypeNamed(string typeName, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            return SelectType(VisibleTypesNamedLocked(typeName, requested));
        }
    }

    /// <summary>
    /// Gets the CLR name a Socordia type name stands for: <c>string</c> is <c>String</c>, <c>i32</c> is <c>Int32</c>.
    /// </summary>
    /// <param name="typeName">The Socordia type name.</param>
    public static string ClrTypeName(string typeName) => PrimitiveTypeNames.ClrTypeName(typeName);

    // The index stores types by their CLR name without an arity suffix, so lookups normalize both spellings.
    private static string IndexedTypeName(string typeName) => TypeNameSyntax.StripArity(ClrTypeName(typeName));

    /// <summary>
    /// Gets the type a static library function returns, written the way Socordia writes it, for
    /// <c>System.Console::ReadLine()</c>. Overloads that return different types give no answer, because the call
    /// decides which one runs.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="functionName">The function name.</param>
    public static string? StaticReturnType(string qualifiedTypeName, string functionName) =>
        MethodReturnType(qualifiedTypeName, functionName, isStatic: true, []);

    /// <summary>
    /// Gets the type a static library function returns, scoped to the core libraries, the base library and the
    /// project's referenced assemblies.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="functionName">The function name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static string? StaticReturnType(string qualifiedTypeName, string functionName,
        IEnumerable<string> projectAssemblies) =>
        MethodReturnType(qualifiedTypeName, functionName, isStatic: true, projectAssemblies);

    /// <summary>
    /// Gets the type an instance or static library method returns, written the way Socordia writes it.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="methodName">The method name.</param>
    /// <param name="isStatic">Whether to look at static rather than instance methods.</param>
    public static string? MethodReturnType(string qualifiedTypeName, string methodName, bool isStatic) =>
        MethodReturnType(qualifiedTypeName, methodName, isStatic, []);

    /// <summary>
    /// Gets the type an instance or static library method returns, scoped to the core libraries, the base library and
    /// the project's referenced assemblies.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="methodName">The method name.</param>
    /// <param name="isStatic">Whether to look at static rather than instance methods.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static string? MethodReturnType(string qualifiedTypeName, string methodName, bool isStatic,
        IEnumerable<string> projectAssemblies)
    {
        var flags = BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance);

        var returnTypes = LibraryTypesNamed(qualifiedTypeName, projectAssemblies)
            .SelectMany(type => type.GetMethods(flags))
            .Where(method => method.Name == methodName)
            .Select(method => method.ReturnType)
            .Distinct()
            .ToList();

        return returnTypes.Count == 1 ? ToSocordiaTypeName(returnTypes[0]) : null;
    }

    /// <summary>
    /// Gets the type of a library property or field, written the way Socordia writes it. <see langword="null"/> when
    /// the name is unknown or belongs to several members with different types.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="memberName">The property or field name.</param>
    public static string? ValueType(string qualifiedTypeName, string memberName) =>
        ValueType(qualifiedTypeName, memberName, []);

    /// <summary>
    /// Gets the type of a library property or field, scoped to the core libraries, the base library and the project's
    /// referenced assemblies.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="memberName">The property or field name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static string? ValueType(string qualifiedTypeName, string memberName,
        IEnumerable<string> projectAssemblies)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        var types = LibraryTypesNamed(qualifiedTypeName, projectAssemblies)
            .SelectMany(type => type.GetProperties(flags).Where(property => property.Name == memberName)
                .Select(property => property.PropertyType)
                .Concat(type.GetFields(flags).Where(field => field.Name == memberName)
                    .Select(field => field.FieldType)))
            .Distinct()
            .ToList();

        return types.Count == 1 ? ToSocordiaTypeName(types[0]) : null;
    }

    /// <summary>
    /// Gets a library type written the way Socordia writes it; <see langword="null"/> for void, generic and array
    /// types.
    /// </summary>
    /// <param name="type">The CLR type.</param>
    public static string? ToSocordiaTypeName(ClrType? type)
    {
        if (type is null || type == typeof(void))
            return null;

        if (PrimitiveTypeNames.TryGetName(type, out var primitive))
            return primitive;

        return type.IsGenericType || type.IsArray || type.IsByRef || type.IsPointer ? null : type.FullName;
    }

    /// <summary>
    /// Gets a library type written the way a signature displays it, including generic arguments and arrays, for the
    /// parameter and return types of an overload.
    /// </summary>
    /// <param name="type">The CLR type.</param>
    public static string? DisplayOfType(ClrType? type)
    {
        if (type is null || type == typeof(void))
            return null;

        if (ToSocordiaTypeName(type) is { } primitive)
            return primitive;

        // A runtime array is the `mut T[]` of the language; the default `T[]` is an immutable array.
        if (type.IsArray)
            return $"mut {DisplayOfType(type.GetElementType())}[]";

        if (type.IsByRef)
            return DisplayOfType(type.GetElementType());

        if (type.IsGenericType)
        {
            var name = TypeNameSyntax.StripArity(type.GetGenericTypeDefinition().FullName ?? type.Name);
            var arguments = type.GetGenericArguments().Select(DisplayOfType);
            return $"{name}<{string.Join(", ", arguments)}>";
        }

        return type.FullName ?? type.Name;
    }

    /// <summary>
    /// Gets all public library types the index knows, for completion in positions that expect a type name.
    /// </summary>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IReadOnlyList<ClrType> KnownLibraryTypes(IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var visible = VisibleAssemblies(requested);
            return TypesByName.Values
                .SelectMany(types => types)
                .Where(type => IsVisible(type, visible))
                .ToList();
        }
    }

    /// <summary>
    /// Gets the public members of that type. <see langword="null"/> when no known library declares such a type.
    /// </summary>
    /// <param name="typeName">The simple or qualified type name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static LibraryMembers? MembersOf(string typeName, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var type = SelectType(VisibleTypesNamedLocked(typeName, requested));
            return type is null ? null : MembersOfType(type);
        }
    }

    /// <summary>
    /// Gets the reflected methods of a library type with that name, filtered to static or instance and to public
    /// members.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="methodName">The method name.</param>
    /// <param name="isStatic">Whether to look at static rather than instance methods.</param>
    public static IReadOnlyList<MethodInfo> MethodsOf(string qualifiedTypeName, string methodName, bool isStatic) =>
        MethodsOf(qualifiedTypeName, methodName, isStatic, []);

    /// <summary>
    /// Gets the reflected methods of a library type with that name over the core libraries and the assemblies of the
    /// project, for overloads in a project's referenced libraries.
    /// </summary>
    /// <param name="qualifiedTypeName">The qualified name of the declaring type.</param>
    /// <param name="methodName">The method name.</param>
    /// <param name="isStatic">Whether to look at static rather than instance methods.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IReadOnlyList<MethodInfo> MethodsOf(string qualifiedTypeName, string methodName, bool isStatic,
        IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var flags = BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            return VisibleTypesNamedLocked(qualifiedTypeName, requested)
                .SelectMany(type => type.GetMethods(flags))
                .Where(method => method.Name == methodName)
                .ToList();
        }
    }

    /// <summary>
    /// Gets the free functions a module carries for a referenced library. They are the public static methods of its
    /// <c>Globals</c> type, the same shape the compiler writes a module's top-level functions as.
    /// </summary>
    /// <param name="namespace">The library namespace.</param>
    /// <param name="name">The function name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IReadOnlyList<MethodInfo> FreeFunctionMethods(string @namespace, string name,
        IEnumerable<string> projectAssemblies) =>
        FreeFunctionsIn(@namespace, projectAssemblies).Where(method => method.Name == name).ToList();

    /// <summary>
    /// Gets all free functions a module carries for a referenced library namespace.
    /// </summary>
    /// <param name="namespace">The library namespace.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IReadOnlyList<MethodInfo> FreeFunctionsIn(string @namespace, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            if (!TypesByName.TryGetValue("Globals", out var types))
                return [];

            var visible = VisibleAssemblies(requested);
            return types
                .Where(type => IsVisible(type, visible) && type.Namespace == @namespace)
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static
                                                    | BindingFlags.DeclaredOnly))
                .Where(method => !method.IsSpecialName && !method.IsAbstract && !method.Name.StartsWith('<'))
                .ToList();
        }
    }

    /// <summary>
    /// Gets the constructors of a library type, for overload completion and signature help on
    /// <c>Type::new(...)</c>.
    /// </summary>
    /// <param name="typeName">The simple or qualified type name.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IReadOnlyList<ConstructorInfo> ConstructorsOf(string typeName, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var type = SelectType(VisibleTypesNamedLocked(typeName, requested));
            return type is null ? [] : type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        }
    }

    private static LibraryMembers MembersOfType(ClrType type)
    {
        if (MembersByType.TryGetValue(type, out var known))
            return known;

        HashSet<string> instanceMethods = new(StringComparer.Ordinal);
        HashSet<string> staticMethods = new(StringComparer.Ordinal);
        HashSet<string> instanceValues = new(StringComparer.Ordinal);
        HashSet<string> staticValues = new(StringComparer.Ordinal);

        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
        {
            // Property accessors are called `get_Length`; the source writes the property and no call.
            if (method.IsSpecialName)
                continue;

            (method.IsStatic ? staticMethods : instanceMethods).Add(method.Name);
        }

        HashSet<string> staticProperties = new(StringComparer.Ordinal);
        HashSet<string> instanceProperties = new(StringComparer.Ordinal);

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
        {
            var isStatic = property.GetMethod?.IsStatic ?? property.SetMethod?.IsStatic ?? false;
            (isStatic ? staticValues : instanceValues).Add(property.Name);

            (isStatic ? staticProperties : instanceProperties).Add(property.Name);
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
        {
            (field.IsStatic ? staticValues : instanceValues).Add(field.Name);
        }

        MembersByType[type] = known = new LibraryMembers(instanceMethods, staticMethods, instanceValues, staticValues,
            staticProperties, instanceProperties);

        return known;
    }

    /// <summary>
    /// Gets the type names a namespace declares, from the core libraries and the libraries the project reaches.
    /// </summary>
    /// <param name="namespace">The namespace to inspect.</param>
    /// <param name="projectAssemblies">The paths of the project's referenced assemblies.</param>
    public static IEnumerable<string> TypeNamesInNamespace(string @namespace, IEnumerable<string> projectAssemblies)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            var visible = VisibleAssemblies(requested);
            return NamespaceTypeNames.TryGetValue(@namespace, out var names)
                ? names.Where(entry => IsVisible(entry, visible))
                    .Select(entry => entry.Name)
                    .Distinct(StringComparer.Ordinal)
                    .ToList()
                : [];
        }
    }
}
