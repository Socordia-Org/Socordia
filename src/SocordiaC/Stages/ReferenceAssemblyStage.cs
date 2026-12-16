using Flo;

namespace SocordiaC.Stages;

// Writes the reference assembly once the full assembly is saved: the public API with every body replaced by a throw,
// so no implementation is shipped. Runs after SaveModuleStage, so the full assembly is never affected.
public sealed class ReferenceAssemblyStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        if (context.Settings.EmitReference && !context.HasErrors)
        {
            var path = ReferencePath(context.Settings.OutputPath);
            ReferenceModule.Write(context, path);
        }

        return await next.Invoke(context);
    }

    // The reference sits next to the full assembly under a `.ref.dll` name, so both can live in one output folder.
    public static string ReferencePath(string outputPath) =>
        Path.Combine(Path.GetDirectoryName(outputPath) ?? string.Empty,
            Path.GetFileNameWithoutExtension(outputPath) + ".ref.dll");
}
