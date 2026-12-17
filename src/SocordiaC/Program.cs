using CommandLine;

namespace SocordiaC;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // `check` compiles without writing output. `build` is the same as calling the compiler without a subcommand,
        // which keeps its behaviour, so existing calls are unchanged.
        if (args.Length > 0 && args[0] == "check")
        {
            return await Check(args[1..]);
        }

        // `format` rewrites the sources with the editor's formatter; the rest of the arguments are files and `--check`.
        if (args.Length > 0 && args[0] == "format")
        {
            return FormatCommand.Run(args[1..]);
        }

        if (args.Length > 0 && args[0] == "build")
        {
            args = args[1..];
        }

        // async void would let Main return before Compile finishes, so the output was never written.
        return await Parser.Default.ParseArguments<DriverSettings>(args)
            .MapResult(
                async options => {
                    var driver = Driver.Create(options);

                    await driver.Compile();

                    // Report every message on the console, and fail the process if any error was recorded.
                    foreach (var message in driver.Messages)
                    {
                        Console.Error.WriteLine($"{message.Severity}: {message}");
                    }

                    return driver.HasErrors ? 1 : 0;
                },
                errors => {
                    foreach (var error in errors)
                    {
                        Console.WriteLine(error.ToString());
                    }
                    return Task.FromResult(1);
                });
    }

    // Checks the sources without writing output. Exit codes: 0 success, 1 errors, 2 invalid call.
    private static async Task<int> Check(string[] args)
    {
        var parsed = Parser.Default.ParseArguments<DriverSettings>(args);
        if (parsed.Value is null)
        {
            return 2;
        }

        var settings = parsed.Value;
        settings.CheckOnly = true;

        if (!IsKnownFormat(settings.ErrorFormat))
        {
            Console.Error.WriteLine($"Unknown --error-format '{settings.ErrorFormat}'. Use text or json.");
            return 2;
        }

        var json = string.Equals(settings.ErrorFormat, "json", StringComparison.OrdinalIgnoreCase);
        var stdout = Console.Out;

        // With json, stdout carries only the document, so anything the compiler logs goes to stderr instead.
        if (json)
        {
            Console.SetOut(Console.Error);
        }

        Driver driver;
        try
        {
            driver = Driver.Create(settings);
            await driver.Compile();
        }
        finally
        {
            Console.SetOut(stdout);
        }

        if (json)
        {
            await Console.Out.WriteLineAsync(DiagnosticJson.Serialize(driver.Messages));
        }
        else
        {
            foreach (var message in driver.Messages)
            {
                Console.Error.WriteLine($"{message.Severity}: {message}");
            }
        }

        return driver.HasErrors ? 1 : 0;
    }

    private static bool IsKnownFormat(string format) =>
        string.Equals(format, "text", StringComparison.OrdinalIgnoreCase)
        || string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);
}