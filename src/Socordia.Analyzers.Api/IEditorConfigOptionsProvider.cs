namespace Socordia.LSP.Configuration;

// Resolves the .editorconfig properties that apply to a source file. The result is cached per file, so callers can
// ask on every diagnostic pass without reading the disk each time.
public interface IEditorConfigOptionsProvider
{
    // The effective properties for the file, with keys compared case-insensitively. A file without any applicable
    // .editorconfig yields an empty dictionary.
    IReadOnlyDictionary<string, string> GetOptions(string filePath);

    // Drops every cached result, so the next request reads the .editorconfig files again. Needed when an .editorconfig
    // changes, since one file can affect every source file below it.
    void Invalidate();
}

// Reads the .editorconfig chain of a file. Kept apart from the provider so the cache can be tested without the disk.
public interface IEditorConfigReader
{
    IReadOnlyDictionary<string, string> Read(string filePath);

    // Forgets the directory chains resolved so far.
    void Reset();
}
