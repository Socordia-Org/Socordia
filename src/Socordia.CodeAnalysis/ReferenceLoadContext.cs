using System.Reflection;
using System.Runtime.Loader;

namespace Socordia.CodeAnalysis;

// The context the referenced libraries are loaded into. The runtime library is taken from the compiler's own context,
// so the types a library hands to the compiler, such as a mixin template, are the compiler's types.
internal sealed class ReferenceLoadContext(IReadOnlyDictionary<string, string> registered) : AssemblyLoadContext("Socordia references", isCollectible: true)
{
    private readonly Dictionary<string, string> _paths = new(StringComparer.OrdinalIgnoreCase);

    public Assembly LoadReference(string path)
    {
        var name = AssemblyName.GetAssemblyName(path).Name!;
        _paths[name] = path;

        return LoadFromAssemblyName(new AssemblyName(name));
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name == "Socordia.Runtime")
        {
            return GetLoadContext(typeof(ReferenceLoadContext).Assembly)!
                .LoadFromAssemblyName(new AssemblyName(assemblyName.Name));
        }

        if (!_paths.TryGetValue(assemblyName.Name!, out var path)
            && !registered.TryGetValue(assemblyName.Name!, out path))
        {
            return null;
        }

        // Loaded from memory, so the file stays unlocked and the referenced project can be built again while the
        // process, such as a reused MSBuild node, is still running.
        using var stream = new MemoryStream(File.ReadAllBytes(path));

        return LoadFromStream(stream);
    }
}
