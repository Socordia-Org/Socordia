using CommandLine;

namespace SocordiaC;

public static class Program
{
    public static async Task<int> Main(string[] args)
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
}