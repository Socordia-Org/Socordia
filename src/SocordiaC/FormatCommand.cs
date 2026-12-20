using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Formatting;
using Socordia.LSP.Configuration;

namespace SocordiaC;

// `scc format <Dateien> [--check]`: formats the sources with the formatter and .editorconfig options the editor uses.
// Only files whose text changes are written. `--check` names those files without writing. A file with syntax errors
// is never overwritten.
public static class FormatCommand
{
    // Exit codes: 0 when nothing needs formatting, 1 when a file needs formatting or cannot be read, 2 for a bad call.
    public static int Run(string[] args)
    {
        if (args.Any(arg => arg == "--help" || arg == "-h"))
        {
            Console.WriteLine("Usage: scc format <files> [--check]");
            return 0;
        }

        var check = false;
        var files = new List<string>();
        foreach (var argument in args)
        {
            if (argument == "--check")
            {
                check = true;
            }
            else if (argument.StartsWith('-'))
            {
                Console.Error.WriteLine($"error: unknown option '{argument}'");
                Console.Error.WriteLine("Usage: scc format <files> [--check]");
                return 2;
            }
            else
            {
                files.Add(argument);
            }
        }

        if (files.Count == 0)
        {
            Console.Error.WriteLine("Usage: scc format <files> [--check]");
            return 2;
        }

        // Same .editorconfig reader and option mapping as the LSP's formatting handler.
        var editorConfig = new EditorConfigOptionsProvider(new EditorConfigReader());
        var result = 0;
        foreach (var file in files)
        {
            var outcome = FormatFile(file, check, editorConfig);
            if (outcome != 0)
            {
                result = 1;
            }
        }

        return result;
    }

    private static int FormatFile(string file, bool check, EditorConfigOptionsProvider editorConfig)
    {
        if (!File.Exists(file))
        {
            Console.Error.WriteLine($"error: {file} does not exist");
            return 1;
        }

        string original;
        try
        {
            original = File.ReadAllText(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"error: {file}: {exception.Message}");
            return 1;
        }

        // A file that does not parse is reported and left as it is, so the formatter never rewrites broken code.
        var unit = CompilationUnit.FromText(file, original);
        if (unit.Messages.Any(message => message.Severity == MessageSeverity.Error))
        {
            Console.Error.WriteLine($"error: {file} has syntax errors and was not formatted");
            return 1;
        }

        var formatting = EditorFormattingOptions.From(editorConfig.GetOptions(file));
        var formatted = Formatter.Format(original, formatting);
        if (formatted == original)
        {
            return 0;
        }

        if (check)
        {
            Console.WriteLine(file);
            return 1;
        }

        try
        {
            File.WriteAllText(file, formatted);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"error: {file}: {exception.Message}");
            return 1;
        }

        Console.WriteLine($"formatted {file}");
        return 0;
    }
}
