using Flo;

namespace SocordiaC.Stages;

// Runs the analyzers the project lists over the validated trees. Their findings are reported with the build's messages.
public sealed class AnalyzersStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var assemblies = (context.Settings.Analyzers ?? []).ToList();
        if (assemblies.Count > 0)
        {
            context.Messages.AddRange(Analysis.AnalyzerRunner.Run(context.Trees.Select(tree => tree), assemblies));
        }

        return await next.Invoke(context);
    }
}