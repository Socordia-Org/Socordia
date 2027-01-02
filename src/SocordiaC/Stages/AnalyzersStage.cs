using Flo;

namespace SocordiaC.Stages;

// Runs the analyzers the project lists over the validated trees. Their findings are reported with the build's messages.
public sealed class AnalyzersStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        // The built-in rules always run, so the project's own analyzers are the only extra set.
        var assemblies = (context.Settings.Analyzers ?? []).ToList();
        // The references give the names their libraries declare, so a rule reads them as it does in the editor. The
        // runtime's core library is referenced by every build, so its names count too, as they do in the compiler.
        // ReferenceAssemblies also holds the assemblies loaded by default, such as System.Linq.
        var references = Compilation.Utils.ReferenceAssemblies.ToList();
        // The core library and the framework assemblies of the runtime, where Console and the other System types live.
        var runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        foreach (var file in new[] { "System.Private.CoreLib.dll", "System.Console.dll", "System.Runtime.dll" })
        {
            var path = Path.Combine(runtime, file);
            if (File.Exists(path) && !references.Contains(path))
                references.Add(path);
        }
        context.Messages.AddRange(Analysis.AnalyzerRunner.Run(context.Trees.Select(tree => tree), assemblies, references));

        return await next.Invoke(context);
    }
}