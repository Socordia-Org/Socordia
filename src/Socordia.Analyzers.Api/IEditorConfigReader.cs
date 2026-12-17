namespace Socordia.LSP.Configuration;

// Reads the .editorconfig chain of a file. Kept apart from the provider so the cache can be tested without the disk.
public interface IEditorConfigReader
{
    IReadOnlyDictionary<string, string> Read(string filePath);

    // Forgets the directory chains resolved so far.
    void Reset();
}
