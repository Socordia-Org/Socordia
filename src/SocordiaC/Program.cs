using System.Reflection;
using CommandLine;

namespace SocordiaC;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // The CLI's own version is handled before parsing so it does not conflict with the compiler's --version option.
        if (args.Length == 1 && args[0] == "--version")
        {
            return PrintVersion();
        }

        if (args.Length == 1 && (args[0] == "--help" || args[0] == "-h"))
        {
            PrintHelp();
            return 0;
        }

        if (args.Length > 0)
        {
            switch (args[0])
            {
                case "check":
                    return await Check(args[1..]);
                case "build":
                    return await Build(args[1..]);
                case "doc":
                    return await DocCommand.Run(args[1..]);
                case "format":
                    return FormatCommand.Run(args[1..]);
            }
        }

        // Calls without a subcommand keep the compiler's original behaviour, including output and exit codes.
        return await Legacy(args);
    }

    private static async Task<int> Legacy(string[] args)
    {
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

    // Builds like the legacy invocation, with the shared diagnostics format and exit codes of the local commands.
    private static async Task<int> Build(string[] args)
    {
        if (CompilationCommand.IsHelpRequest(args))
        {
            Console.WriteLine("Usage: scc build [options] <files>");
            CompilationCommand.ShowHelp<DriverSettings>();
            return 0;
        }

        if (!CompilationCommand.TryParse<DriverSettings>(args, out var settings)
            || !CompilationCommand.ValidateErrorFormat(settings))
        {
            return 2;
        }

        return await CompilationCommand.CompileAndReport(settings);
    }

    // Checks the sources without writing output. Exit codes: 0 success, 1 errors, 2 invalid call.
    private static async Task<int> Check(string[] args)
    {
        if (CompilationCommand.IsHelpRequest(args))
        {
            Console.WriteLine("Usage: scc check [options] <files>");
            CompilationCommand.ShowHelp<DriverSettings>();
            return 0;
        }

        if (!CompilationCommand.TryParse<DriverSettings>(args, out var settings)
            || !CompilationCommand.ValidateErrorFormat(settings))
        {
            return 2;
        }

        settings.CheckOnly = true;
        return await CompilationCommand.CompileAndReport(settings);
    }

    private static int PrintVersion()
    {
        var assembly = typeof(Program).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = string.IsNullOrWhiteSpace(informational)
            ? assembly.GetName().Version?.ToString() ?? "unknown"
            : informational.Split('+', 2)[0];

        Console.WriteLine($"SocordiaC {version}");
        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Usage: scc <command> [options] <files>");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  build <files>    Build an assembly (legacy invocation: scc <files>)");
        Console.WriteLine("  check <files>    Check sources without writing output");
        Console.WriteLine("  format <files>   Format sources (--check reports without writing)");
        Console.WriteLine("  doc <files>      Write documentation (--output <path>, --format xml|html)");
        Console.WriteLine();
        Console.WriteLine("Options: --version, <command> --help");
        Console.WriteLine("Without a subcommand, the compiler options remain available unchanged.");
    }
}