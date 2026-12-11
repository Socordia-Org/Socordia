using CommandLine;

namespace SocordiaC;

public static class Program
{
    public static async Task Main(string[] args)
    {
        // async void would let Main return before Compile finishes, so the output was never written.
        await Parser.Default.ParseArguments<DriverSettings>(args)
            .MapResult(
                async options => {
                    var driver = Driver.Create(options);

                    await driver.Compile();
                    return 0;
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