using Socordia.CodeAnalysis;
using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Mixins;

// A type of a referenced assembly, described as a class declaration, so a mixin expanded for it can read its members the
// same way it reads the members of a declared type. The public instance fields are described as fields and, so that a
// mixin repeating over properties sees them too, as read-only properties.
public static class ReferencedType
{
    // `typeArguments` are the type arguments the type was written with, as written text, so `ValueTuple<i32, string>` gives
    // its generic parameters their written types. The number of arguments selects the generic type with that many parameters.
    public static ClassDeclaration? Of(string name, IEnumerable<string> assemblies, IReadOnlyList<string>? typeArguments = null)
    {
        var arity = typeArguments?.Count ?? 0;

        var type = Matching(name, assemblies, arity).FirstOrDefault();

        return type is null ? null : Describe(type, typeArguments ?? []);
    }

    // The full names of the referenced types a short or full name can stand for.
    public static IReadOnlyList<string> FullNamesOf(string name, IEnumerable<string> assemblies, int arity = 0) =>
        Matching(name, assemblies, arity)
            .Select(FullNameOf)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    private static IEnumerable<Type> Matching(string name, IEnumerable<string> assemblies, int arity) =>
        assemblies
            .Select(TryLoad)
            .Where(assembly => assembly is not null)
            .SelectMany(assembly => ExportedTypes(assembly!))
            .Where(candidate => (name.Contains('.') ? FullNameOf(candidate) == name : NameText.StripArity(candidate.Name) == name)
                                && (candidate.IsGenericTypeDefinition ? candidate.GetGenericArguments().Length : 0) == arity);

    private static string FullNameOf(Type type) =>
        string.IsNullOrEmpty(type.Namespace)
            ? NameText.StripArity(type.Name)
            : $"{type.Namespace}.{NameText.StripArity(type.Name)}";

    // The parameters of the widest public constructor of a referenced class, or null when there is no such class.
    public static IReadOnlyList<(string Name, string Type)>? ConstructorOf(string name, IEnumerable<string> assemblies) =>
        assemblies
            .Select(TryLoad)
            .Where(assembly => assembly is not null)
            .SelectMany(assembly => ExportedTypes(assembly!))
            .FirstOrDefault(candidate => candidate.IsClass && candidate.Name == name)?
            .GetConstructors()
            .Select(constructor => constructor.GetParameters())
            .MaxBy(parameters => parameters.Length)?
            .Select(parameter => (parameter.Name!, SocordiaNameOf(parameter.ParameterType)))
            .ToList();

    // The parameters of every public constructor of a referenced type.
    public static IReadOnlyList<IReadOnlyList<(string Name, string Type)>> ConstructorsOf(string name,
        IEnumerable<string> assemblies) =>
        Find(name, assemblies)?.GetConstructors()
            .Select(IReadOnlyList<(string, string)> (constructor) => constructor.GetParameters()
                .Select(parameter => (parameter.Name!, SocordiaNameOf(parameter.ParameterType)))
                .ToList())
            .ToList()
        ?? [];

    // The member names of a referenced enum, or null when the name is no enum.
    public static IReadOnlyList<string>? EnumMembersOf(string name, IEnumerable<string> assemblies) =>
        Find(name, assemblies) is { IsEnum: true } type ? type.GetEnumNames() : null;

    private static Type? Find(string name, IEnumerable<string> assemblies) =>
        assemblies
            .Select(TryLoad)
            .Where(assembly => assembly is not null)
            .SelectMany(assembly => ExportedTypes(assembly!))
            .FirstOrDefault(candidate => name.Contains('.') ? FullNameOf(candidate) == name : candidate.Name == name);

    private static ClassDeclaration Describe(Type type, IReadOnlyList<string> typeArguments)
    {
        // The generic parameters of the metadata type, mapped to the types the declaration was written with.
        var parameters = type.IsGenericTypeDefinition ? type.GetGenericArguments() : [];
        var written = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < parameters.Length && index < typeArguments.Count; index++)
            written[parameters[index].Name] = typeArguments[index];

        var members = new List<AstNode>();

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var fieldType = TypeNameOf(field.FieldType, written);
            members.Add(new VariableStatement(field.Name, fieldType, new LiteralNode(null),
                isMutable: !field.IsInitOnly));
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            members.Add(new PropertyDeclaration(property.Name,
                Getter(property.Name, TypeNameOf(property.PropertyType, written)),
                property.SetMethod is null
                    ? null
                    : Accessor(property.Name, new SimpleTypeName("void"))));
        }

        return new ClassDeclaration(NameText.StripArity(type.Name), null, [], members)
        {
            FromReference = true,
            FromReferenceFullName = FullNameOf(type),
            FromReferenceValueType = type.IsValueType,
            FromReferenceInterface = type.IsInterface
        };
    }

    // The getter a property is described by. Its signature carries the return type, which is where the type of a property
    // is read; the body is left out, since a mixin only reads and writes the property, it does not compile it.
    private static FunctionDefinition Getter(string name, TypeName type) => Accessor(name, type);

    private static FunctionDefinition Accessor(string name, TypeName type)
    {
        var signature = new Signature(new Identifier(name), type, [], []);
        return new FunctionDefinition(signature, isExpressionBody: false, body: null);
    }

    // The name a member's type has in Socordia. A generic parameter takes the type it was written with, when one was given,
    // and otherwise keeps its name. Primitive types have their own keywords.
    private static TypeName TypeNameOf(Type type, IReadOnlyDictionary<string, string> written)
    {
        if (type.IsGenericParameter && written.TryGetValue(type.Name, out var text))
            return new SimpleTypeName(text);

        return new SimpleTypeName(SocordiaNameOf(type));
    }

    private static string SocordiaNameOf(Type type) =>
        type.FullName is { } fullName && ClrTypeNames.TryGetSocordiaName(fullName, out var name)
            ? name
            : NameText.StripArity(type.Name);

    // An assembly the process already has loaded, such as the runtime's core library, is taken from there. Loading it again
    // from its file fails, so the path is only used for assemblies that are not loaded yet.
    private static Assembly? TryLoad(string path)
    {
        var full = Path.GetFullPath(path);
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => !assembly.IsDynamic
                                        && string.Equals(assembly.Location, full, StringComparison.OrdinalIgnoreCase));
        if (loaded is not null)
            return loaded;

        try
        {
            return ReferenceLoader.Load(full);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static IEnumerable<Type> ExportedTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type is not null)!;
        }
    }
}
