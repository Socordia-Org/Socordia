using CommandLine;
using Message = Socordia.CodeAnalysis.Parsing.Message;

namespace SocordiaC;

// Shared parsing, diagnostics and exit-code handling for the local `build`, `check` and `doc` commands.
internal static class CompilationCommand
{
    public static bool IsHelpRequest(string[] args) =>
        args.Any(arg => arg == "--help" || arg == "-h");

    // The parser for normal invocations never writes to the console: parse errors must not pollute stdout.
    private static Parser CreateParser() => new(settings =>
    {
        settings.AutoHelp = false;
        settings.AutoVersion = false;
        settings.HelpWriter = null;
    });

    private static Parser CreateHelpParser() => new(settings =>
    {
        settings.AutoHelp = true;
        settings.AutoVersion = false;
        settings.HelpWriter = Console.Out;
    });

    public static void ShowHelp<T>() where T : class, new()
    {
        CreateHelpParser().ParseArguments<T>(["--help"]);
    }

    public static bool TryParse<T>(string[] args, out T settings) where T : class, new()
    {
        var parsed = CreateParser().ParseArguments<T>(args);
        if (parsed.Value is { } value)
        {
            settings = value;
            return true;
        }

        if (parsed is NotParsed<T> notParsed)
        {
            foreach (var error in notParsed.Errors)
            {
                Console.Error.WriteLine(error.ToString());
            }
        }

        settings = default!;
        return false;
    }

    public static bool ValidateErrorFormat(DriverSettings settings)
    {
        if (IsKnownFormat(settings.ErrorFormat))
        {
            return true;
        }

        Console.Error.WriteLine($"Unknown --error-format '{settings.ErrorFormat}'. Use text or json.");
        return false;
    }

    public static bool IsKnownFormat(string? format) =>
        string.Equals(format, "text", StringComparison.OrdinalIgnoreCase)
        || string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);

    // Compiles with the shared diagnostics format. With json, stdout carries only the document, so anything the compiler
    // logs while working goes to stderr. `onSuccess` runs before the diagnostics are written, so a failure there is
    // reported in the same document.
    public static async Task<int> CompileAndReport(DriverSettings settings, Action<Driver>? onSuccess = null)
    {
        var json = string.Equals(settings.ErrorFormat, "json", StringComparison.OrdinalIgnoreCase);
        var stdout = Console.Out;

        if (json)
        {
            Console.SetOut(Console.Error);
        }

        Driver driver;
        try
        {
            driver = Driver.Create(settings);
            await driver.Compile();

            if (!driver.HasErrors && onSuccess is not null && !json)
            {
                try
                {
                    onSuccess(driver);
                }
                catch (Exception exception)
                {
                    driver.Messages.Add(Message.Error($"Writing documentation failed: {exception.Message}"));
                }
            }
        }
        finally
        {
            Console.SetOut(stdout);
        }

        if (json)
        {
            if (settings.DebugMixinExpansion is not null && !driver.HasErrors && onSuccess is not null)
            {
                try { onSuccess(driver); }
                catch (Exception exception) { driver.Messages.Add(Message.Error($"Writing mixin trace failed: {exception.Message}")); }
            }
            stdout.WriteLine(DiagnosticJson.Serialize(driver.Messages));
        }
        else
        {
            foreach (var message in driver.Messages)
            {
                Console.Error.WriteLine(DiagnosticTextFormatter.Format(message));
            }
        }

        return driver.HasErrors ? 1 : 0;
    }
}
