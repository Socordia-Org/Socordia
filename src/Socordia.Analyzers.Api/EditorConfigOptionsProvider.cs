namespace Socordia.LSP.Configuration;

// Caches the .editorconfig properties per file. Every access holds one lock, so a read and an invalidation can never
// interleave and leave a stale entry behind.
public sealed class EditorConfigOptionsProvider(IEditorConfigReader reader) : IEditorConfigOptionsProvider
{
    private static readonly IReadOnlyDictionary<string, string> NoOptions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private readonly object _gate = new();
    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> GetOptions(string filePath)
    {
        var key = Normalize(filePath);
        if (key is null)
            return NoOptions;

        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached))
                return cached;

            var read = ReadSafely(key);
            _cache[key] = read;

            return read;
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _cache.Clear();
            reader.Reset();
        }
    }

    private static string? Normalize(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        try
        {
            return Path.GetFullPath(filePath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // A file that cannot be read must not stop diagnostics for the others, so it is treated as having no settings.
    private IReadOnlyDictionary<string, string> ReadSafely(string path)
    {
        try
        {
            return reader.Read(path);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Reading the .editorconfig settings of '{path}' failed: {exception.Message}");
            return NoOptions;
        }
    }
}
