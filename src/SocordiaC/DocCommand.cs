using SocordiaC.Documentation;

namespace SocordiaC;

// `scc doc <Dateien> [--format xml|html] --output <Pfad>`: writes only documentation, never an assembly or PDB.
public static class DocCommand
{
    public static async Task<int> Run(string[] args)
    {
        if (CompilationCommand.IsHelpRequest(args))
        {
            Console.WriteLine("Usage: scc doc <files> --output <path> [--format xml|html] [options]");
            CompilationCommand.ShowHelp<DocSettings>();
            return 0;
        }

        if (!CompilationCommand.TryParse<DocSettings>(args, out var settings))
        {
            return 2;
        }

        if (!CompilationCommand.ValidateErrorFormat(settings))
        {
            return 2;
        }

        if (string.IsNullOrWhiteSpace(settings.Output))
        {
            Console.Error.WriteLine("--output requires a path.");
            return 2;
        }

        var format = (settings.Format ?? "xml").Trim().ToLowerInvariant();
        if (format is not ("xml" or "html"))
        {
            Console.Error.WriteLine($"Unknown --format '{settings.Format}'. Use xml or html.");
            return 2;
        }

        settings.CheckOnly = true;

        return await CompilationCommand.CompileAndReport(settings, driver =>
        {
            if (format == "xml")
            {
                DocumentationWriter.WriteXml(driver, settings.Output);
            }
            else
            {
                DocumentationWriter.WriteHtml(driver, settings.Output);
            }
        });
    }
}
