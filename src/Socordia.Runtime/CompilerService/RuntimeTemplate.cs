using System.Reflection;
using Socordia.Core.CompilerService.Templates;

namespace Socordia.Core.CompilerService;

/// <summary>
/// Consolidated runtime lookup for mixin templates stored on reflected types.
/// </summary>
public static class RuntimeTemplate
{
    private const string DescribeMethodName = "Describe";
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, MixinTemplate?> Cache = new();

    /// <summary>Reads the mixin template exposed by a reflected mixin type.</summary>
    public static MixinTemplate? FromType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Cache.GetOrAdd(type, static candidate =>
        {
            var describe = candidate.GetMethod(DescribeMethodName, BindingFlags.Public | BindingFlags.Static,
                null, Type.EmptyTypes, null);
            if (describe is null || !typeof(MixinTemplate).IsAssignableFrom(describe.ReturnType))
                return null;

            try
            {
                return describe.Invoke(null, null) as MixinTemplate;
            }
            catch (TargetInvocationException)
            {
                return null;
            }
        });
    }

    /// <summary>Returns all public mixin types in an assembly that expose a template.</summary>
    public static IReadOnlyList<MixinTemplate> FromAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var templates = new List<MixinTemplate>();
        foreach (var type in assembly.GetExportedTypes())
        {
            if (FromType(type) is { } template)
                templates.Add(template);
        }

        return templates;
    }

    /// <summary>Returns the template by name from an assembly, or null.</summary>
    public static MixinTemplate? Find(Assembly assembly, string name)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return FromAssembly(assembly).FirstOrDefault(template =>
            string.Equals(template.Name, name, StringComparison.Ordinal));
    }
}
