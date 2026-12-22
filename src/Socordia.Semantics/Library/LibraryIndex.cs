using System.Reflection;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;
using ClrType = System.Type;

namespace Socordia.Semantics.Library;

// The reflection index of the core libraries, the base library and the project's referenced libraries. Assemblies are
// read once and kept for the lifetime of the process; the index is the shared source of library types and members for
// the semantics, the compiler and the language server.
public static class LibraryIndex
{
    private static readonly Dictionary<string, HashSet<string>> TypeNamespaces = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, HashSet<string>> NamespaceTypeNames = new(StringComparer.Ordinal);
    private static readonly HashSet<string> IndexedAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, List<ClrType>> TypesByName = new(StringComparer.Ordinal);
    private static readonly Dictionary<ClrType, LibraryMembers> MembersByType = new();
    private static readonly List<LibraryMixinInfo> Mixins = [];
    private static readonly List<LibraryUnitInfo> Units = [];
    private static readonly object IndexLock = new();

    // The path of the base library every document references without an import. Defaults to the copy beside the
    // running program; a host with a different layout configures it once at start-up.
    public static string BaseLibraryPath { get; private set; } =
        Path.Combine(AppContext.BaseDirectory, "Socordia.Base.dll");

    public static void ConfigureBaseLibrary(string path) => BaseLibraryPath = path;

    // Clears the index. Used by tests that index a different set of libraries.
    public static void Reset()
    {
        lock (IndexLock)
        {
            TypeNamespaces.Clear();
            NamespaceTypeNames.Clear();
            IndexedAssemblies.Clear();
            TypesByName.Clear();
            MembersByType.Clear();
            Mixins.Clear();
            Units.Clear();
        }
    }

    // The mixins the core libraries and the project's libraries declare. With `includeImplicit` false only mixins of
    // the project's own assemblies are returned, which is what the editor's legacy completion path asks for.
    public static IReadOnlyList<LibraryMixinInfo> MixinTypes(IEnumerable<string> projectAssemblies,
        bool includeImplicit = true)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            return includeImplicit ? Mixins.ToList() : FromAssemblies(Mixins, requested);
        }
    }

    // The unit types and unit groups the core libraries and the project's libraries declare.
    public static IReadOnlyList<LibraryUnitInfo> UnitTypes(IEnumerable<string> projectAssemblies,
        bool includeImplicit = true)
    {
        var requested = projectAssemblies.ToList();
        lock (IndexLock)
        {
            EnsureIndexed(requested);

            return includeImplicit ? Units.ToList() : FromAssemblies(Units, requested);
        }
    }

    private static List<T> FromAssemblies<T>(List<T> items, IEnumerable<string> assemblies) where T : notnull =>
        items.Where(item => item switch
        {
            LibraryMixinInfo mixin => Matches(mixin.AssemblyPath, assemblies),
            LibraryUnitInfo unit => Matches(unit.AssemblyPath, assemblies),
            _ => false
        }).ToList();

    private static bool Matches(string? assemblyPath, IEnumerable<string> assemblies)
    {
        if (string.IsNullOrEmpty(assemblyPath))
            return false;

        foreach (var path in assemblies)
        {
            try
            {
                if (string.Equals(Path.GetFullPath(path), assemblyPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch (Exception)
            {
                // An invalid path cannot match a loaded assembly.
            }
        }

        return false;
    }

    // The namespaces that declare a public type with this simple name, in the core libraries and in the
    // libraries the document's project reaches. Only assemblies not yet indexed are read.
    public static IEnumerable<string> NamespacesDeclaring(string typeName, IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            return TypeNamespaces.TryGetValue(typeName, out var found) ? found.ToList() : [];
        }
    }

    // The namespaces the core libraries and the project's libraries declare, for import completion. The index is
    // shared with the type-name lookup, so each assembly is read only once.
    public static IEnumerable<string> KnownNamespaces(IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            return NamespaceTypeNames.Keys.ToList();
        }
    }

    private static void IndexCoreAssemblies()
    {
        // Console, Path and File live outside CoreLib, so their assemblies are listed with it.
        foreach (var assembly in new[]
                 {
                     typeof(int).Assembly, typeof(MacroLibAttribute).Assembly, typeof(List<>).Assembly,
                     typeof(Console).Assembly, typeof(System.IO.File).Assembly
                 }.DistinctBy(candidate => candidate.FullName))
        {
            IndexedAssemblies.Add(assembly.FullName ?? assembly.GetName().Name!);
            IndexLoaded(assembly);
        }

        // The base library is available to every document without a reference, so its types and members are part of
        // the index even when no project assembly is passed.
        if (File.Exists(BaseLibraryPath))
            IndexAssembly(BaseLibraryPath);
    }

    private static void IndexAssembly(string path)
    {
        if (!IndexedAssemblies.Add(path))
            return;

        try
        {
            IndexLoaded(Assembly.LoadFrom(path));
        }
        catch (Exception)
        {
            // A library that does not load contributes no names, but must not stop the lookup.
        }
    }

    private static void IndexLoaded(Assembly assembly)
    {
        foreach (var type in assembly.GetExportedTypes())
        {
            if (type.Namespace is null)
                continue;

            // Generic types carry an arity suffix, such as List`1. The lookup uses the name without it.
            var name = type.Name.Split('`')[0];
            if (!TypeNamespaces.TryGetValue(name, out var namespaces))
                TypeNamespaces[name] = namespaces = new HashSet<string>(StringComparer.Ordinal);
            namespaces.Add(type.Namespace);

            if (!NamespaceTypeNames.TryGetValue(type.Namespace, out var typeNames))
                NamespaceTypeNames[type.Namespace] = typeNames = new HashSet<string>(StringComparer.Ordinal);

            typeNames.Add(name);
            if (name.EndsWith("Attribute", StringComparison.Ordinal) && name.Length > "Attribute".Length)
                typeNames.Add(name[..^"Attribute".Length]);

            if (!TypesByName.TryGetValue(name, out var types))
                TypesByName[name] = types = [];
            types.Add(type);

            IndexMetadata(type, assembly.Location);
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
        if (IndexedAssemblies.Count == 0)
            IndexCoreAssemblies();

        foreach (var path in projectAssemblies)
            IndexAssembly(path);
    }

    // True when the core libraries or the libraries of the project declare a public type with that simple name.
    public static bool DeclaresType(string typeName, IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            return TypesByName.ContainsKey(ClrTypeName(typeName));
        }
    }

    // The public library types with this simple name (the name without an arity suffix).
    public static IReadOnlyList<ClrType> LibraryTypesNamed(string typeName, IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            return TypesByName.TryGetValue(ClrTypeName(typeName), out var types) ? [.. types] : [];
        }
    }

    // The library type a name stands for: the public type of a namespace the user can name, which need not be the
    // first one indexed. Null when no known library declares it.
    public static ClrType? LibraryTypeNamed(string typeName, IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            if (!TypesByName.TryGetValue(ClrTypeName(typeName), out var types) || types.Count == 0)
                return null;

            // Several libraries can declare a type with the same simple name, and an internal type of the runtime may be
            // indexed first. The public type of a namespace the user can name is the one whose members are offered.
            return types.FirstOrDefault(type => type.IsPublic && type.Namespace?.StartsWith("Internal", StringComparison.Ordinal) != true)
                   ?? types[0];
        }
    }

    // The CLR name a Socordia type name stands for: `string` is `String`, `i32` is `Int32`.
    public static string ClrTypeName(string typeName) => typeName switch
    {
        "string" => "String",
        "bool" => "Boolean",
        "char" => "Char",
        "u8" => "Byte",
        "i8" => "SByte",
        "i16" => "Int16",
        "u16" => "UInt16",
        "i32" => "Int32",
        "u32" => "UInt32",
        "i64" => "Int64",
        "u64" => "UInt64",
        "f16" => "Half",
        "f32" => "Single",
        "f64" => "Double",
        "obj" => "Object",
        _ => typeName
    };

    // The type a static library function returns, written the way Socordia writes it, for `System.Console::ReadLine()`.
    // Overloads that return different types give no answer, because the call decides which one runs.
    public static string? StaticReturnType(string qualifiedTypeName, string functionName) =>
        MethodReturnType(qualifiedTypeName, functionName, isStatic: true);

    // The type an instance or static library method returns, written the way Socordia writes it.
    public static string? MethodReturnType(string qualifiedTypeName, string methodName, bool isStatic)
    {
        var (simple, @namespace) = SplitTypeName(qualifiedTypeName);
        var flags = BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance);

        var returnTypes = LibraryTypesNamed(simple, [])
            .Where(type => @namespace is null || type.Namespace == @namespace)
            .SelectMany(type => type.GetMethods(flags))
            .Where(method => method.Name == methodName)
            .Select(method => method.ReturnType)
            .Distinct()
            .ToList();

        return returnTypes.Count == 1 ? ToSocordiaTypeName(returnTypes[0]) : null;
    }

    // The type of a library property or field, written the way Socordia writes it. Null when the name is unknown or
    // belongs to several members with different types.
    public static string? ValueType(string qualifiedTypeName, string memberName)
    {
        var (simple, @namespace) = SplitTypeName(qualifiedTypeName);
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        var types = LibraryTypesNamed(simple, [])
            .Where(type => @namespace is null || type.Namespace == @namespace)
            .SelectMany(type => type.GetProperties(flags).Where(property => property.Name == memberName)
                .Select(property => property.PropertyType)
                .Concat(type.GetFields(flags).Where(field => field.Name == memberName)
                    .Select(field => field.FieldType)))
            .Distinct()
            .ToList();

        return types.Count == 1 ? ToSocordiaTypeName(types[0]) : null;
    }

    private static (string Simple, string? Namespace) SplitTypeName(string qualifiedTypeName)
    {
        var lastDot = qualifiedTypeName.LastIndexOf('.');
        var simple = lastDot < 0 ? qualifiedTypeName : qualifiedTypeName[(lastDot + 1)..];
        var @namespace = lastDot < 0 ? null : qualifiedTypeName[..lastDot];
        return (simple, @namespace);
    }

    // A library type written the way Socordia writes it; null for void, generic and array types.
    public static string? ToSocordiaTypeName(ClrType? type)
    {
        if (type is null || type == typeof(void))
            return null;

        return type switch
        {
            _ when type == typeof(string) => "string",
            _ when type == typeof(bool) => "bool",
            _ when type == typeof(char) => "char",
            _ when type == typeof(byte) => "u8",
            _ when type == typeof(sbyte) => "i8",
            _ when type == typeof(short) => "i16",
            _ when type == typeof(ushort) => "u16",
            _ when type == typeof(int) => "i32",
            _ when type == typeof(uint) => "u32",
            _ when type == typeof(long) => "i64",
            _ when type == typeof(ulong) => "u64",
            _ when type == typeof(float) => "f32",
            _ when type == typeof(double) => "f64",
            _ when type == typeof(Half) => "f16",
            _ when type.IsGenericType || type.IsArray || type.IsByRef || type.IsPointer => null,
            _ => type.FullName
        };
    }

    // A library type written the way a signature displays it, including generic arguments and arrays, for the
    // parameter and return types of an overload.
    public static string? DisplayOfType(ClrType? type)
    {
        if (type is null || type == typeof(void))
            return null;

        if (ToSocordiaTypeName(type) is { } primitive)
            return primitive;

        if (type.IsArray)
            return $"{DisplayOfType(type.GetElementType())}[]";

        if (type.IsByRef)
            return DisplayOfType(type.GetElementType());

        if (type.IsGenericType)
        {
            var name = type.GetGenericTypeDefinition().FullName ?? type.Name;
            var open = name.IndexOf('`');
            if (open >= 0)
                name = name[..open];
            var arguments = type.GetGenericArguments().Select(DisplayOfType);
            return $"{name}<{string.Join(", ", arguments)}>";
        }

        return type.FullName ?? type.Name;
    }

    // All public library types the index knows, for completion in positions that expect a type name.
    public static IReadOnlyList<ClrType> KnownLibraryTypes(IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            return [.. TypesByName.Values.SelectMany(types => types)];
        }
    }

    // The public members of that type. Null when no known library declares such a type.
    public static LibraryMembers? MembersOf(string typeName, IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            var type = LibraryTypeNamed(LastSegment(typeName), projectAssemblies);
            return type is null ? null : MembersOfType(type);
        }
    }

    // The reflected methods of a library type with that name, filtered to static or instance and to public members.
    public static IReadOnlyList<MethodInfo> MethodsOf(string qualifiedTypeName, string methodName, bool isStatic) =>
        MethodsOf(qualifiedTypeName, methodName, isStatic, []);

    // The same lookup over the core libraries and the assemblies of the project, for overloads in a project's
    // referenced libraries.
    public static IReadOnlyList<MethodInfo> MethodsOf(string qualifiedTypeName, string methodName, bool isStatic,
        IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            var (simple, @namespace) = SplitTypeName(qualifiedTypeName);
            var flags = BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance);

            if (!TypesByName.TryGetValue(ClrTypeName(simple), out var types))
                return [];

            return types
                .Where(type => @namespace is null || type.Namespace == @namespace)
                .SelectMany(type => type.GetMethods(flags))
                .Where(method => method.Name == methodName)
                .ToList();
        }
    }

    // The free functions a module carries for a referenced library. They are the public static methods of its
    // `Globals` type, the same shape the compiler writes a module's top-level functions as.
    public static IReadOnlyList<MethodInfo> FreeFunctionMethods(string @namespace, string name,
        IEnumerable<string> projectAssemblies) =>
        FreeFunctionsIn(@namespace, projectAssemblies).Where(method => method.Name == name).ToList();

    public static IReadOnlyList<MethodInfo> FreeFunctionsIn(string @namespace, IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            if (!TypesByName.TryGetValue("Globals", out var types))
                return [];

            return types
                .Where(type => type.Namespace == @namespace)
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static
                                                    | BindingFlags.DeclaredOnly))
                .Where(method => !method.IsSpecialName && !method.IsAbstract && !method.Name.StartsWith('<'))
                .ToList();
        }
    }

    // The constructors of a library type, for overload completion and signature help on `Type::new(...)`.
    public static IReadOnlyList<ConstructorInfo> ConstructorsOf(string typeName, IEnumerable<string> projectAssemblies)
    {
        var (simple, @namespace) = SplitTypeName(typeName);
        var types = LibraryTypesNamed(simple, projectAssemblies);
        var type = @namespace is null
            ? LibraryTypeNamed(simple, projectAssemblies)
            : types.FirstOrDefault(candidate => candidate.Namespace == @namespace);

        return type is null ? [] : type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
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

    // The type names a namespace declares, from the core libraries and the libraries the project reaches.
    public static IEnumerable<string> TypeNamesInNamespace(string @namespace, IEnumerable<string> projectAssemblies)
    {
        lock (IndexLock)
        {
            EnsureIndexed(projectAssemblies);

            return NamespaceTypeNames.TryGetValue(@namespace, out var names) ? names.ToList() : [];
        }
    }

    private static string LastSegment(string qualified)
    {
        var dot = qualified.LastIndexOf('.');
        return dot < 0 ? qualified : qualified[(dot + 1)..];
    }
}
