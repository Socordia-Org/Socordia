using EditorConfig.Core;

namespace Socordia.LSP.Configuration;

// Adapter for the editorconfig package. The parser keeps a chain per directory, so Reset replaces it, and its calls
// are serialized because the package does not document its parser as thread-safe.
public sealed class EditorConfigReader : IEditorConfigReader
{
    private readonly object _gate = new();
    private EditorConfigParser _parser = new();

    public IReadOnlyDictionary<string, string> Read(string filePath)
    {
        lock (_gate)
        {
            var configuration = _parser.Parse(filePath);

            var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in configuration.Properties)
                properties[pair.Key] = pair.Value;

            return properties;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _parser = new EditorConfigParser();
        }
    }
}
