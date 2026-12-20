using Flo;
using SocordiaC.Documentation;

namespace SocordiaC.Stages;

// Writes the doc comments of the types and functions to an XML file next to the assembly, once the assembly is saved.
public sealed class DocumentationStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        if (context.Settings.Documentation && !context.HasErrors)
        {
            var assembly = Path.GetFileNameWithoutExtension(context.Settings.OutputPath);
            var path = Path.ChangeExtension(context.Settings.OutputPath, ".xml");
            DocumentationWriter.WriteXml(context, path, assembly);
        }

        return await next.Invoke(context);
    }
}
