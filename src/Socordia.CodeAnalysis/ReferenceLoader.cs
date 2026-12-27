using System.Reflection;
using System.Runtime.InteropServices;

namespace Socordia.CodeAnalysis;

// Loads a referenced library for reflection without locking its file.
public static class ReferenceLoader
{
    private static readonly Dictionary<string, (DateTime Written, Assembly Assembly)> Loaded =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly object Gate = new();
    private static ReferenceLoadContext _context = new();

    public static Assembly Load(string path)
    {
        var full = Path.GetFullPath(path);

        // The runtime's assemblies are loaded by the process itself.
        if (full.StartsWith(RuntimeEnvironment.GetRuntimeDirectory(), StringComparison.OrdinalIgnoreCase))
        {
            return Assembly.Load(AssemblyName.GetAssemblyName(full));
        }

        lock (Gate)
        {
            var written = File.GetLastWriteTimeUtc(full);
            if (Loaded.TryGetValue(full, out var entry))
            {
                if (entry.Written == written)
                {
                    return entry.Assembly;
                }

                // A context cannot hold two versions of a library, so a rebuilt one starts a new context.
                Loaded.Clear();
                _context.Unload();
                _context = new ReferenceLoadContext();
            }

            var assembly = _context.LoadReference(full);
            Loaded[full] = (written, assembly);

            return assembly;
        }
    }
}
