using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Formatting;

namespace SocordiaC;

// `scc format <Dateien> [--check]`: formats the sources with the formatter the editor uses. Only files whose text
// changes are written. `--check` names those files without writing. A file with syntax errors is never overwritten.
public static class FormatCommand
{
    // Exit codes: 0 when nothing needs formatting, 1 when a file needs formatting or cannot be read, 2 for a bad call.
    public static int Run(string[] args)
    {
        var check = args.Contains("--check");
        var files = args.Where(arg => arg != "--check").ToList();

        if (files.Count == 0)
        {
            Console.Error.WriteLine("Usage: scc format <files> [--check]");
            return 2;
        }

        var result = 0;
        foreach (var file in files)
        {
            var outcome = FormatFile(file, check);
            if (outcome != 0)
            {
                result = 1;
            }
        }

        return result;
    }

    private static int FormatFile(string file, bool check)
    {
        if (!File.Exists(file))
        {
            Console.Error.WriteLine($"error: {file} does not exist");
            return 1;
        }

        var original = File.ReadAllText(file);

        // A file that does not parse is reported and left as it is, so the formatter never rewrites broken code.
        var unit = CompilationUnit.FromText(file, original);
        if (unit.Messages.Any(message => message.Severity == MessageSeverity.Error))
        {
            Console.Error.WriteLine($"error: {file} has syntax errors and was not formatted");
            return 1;
        }

        var formatted = Formatter.Format(original);
        if (formatted == original)
        {
            return 0;
        }

        if (check)
        {
            Console.WriteLine(file);
            return 1;
        }

        File.WriteAllText(file, formatted);
        Console.WriteLine($"formatted {file}");
        return 0;
    }
}
