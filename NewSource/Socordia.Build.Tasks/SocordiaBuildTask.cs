using Socordia.CodeAnalysis.Parsing;
using SocordiaC;

namespace Socordia.Build.Tasks;

public class SocordiaBuildTask : LanguageSdk.Templates.Core.BuildTask<DriverSettings>
{
    protected override bool Execute(DriverSettings settings)
    {
        var driver = Driver.Create(settings);

        foreach (var reference in ReferencePaths)
        {
            try
            {
                // Driver.moduleResolver.Load(reference.ItemSpec);
            }
            catch
            {
            }
        }

        foreach (var er in EmbeddedResources)
        {
            var name = Path.GetFileName(er.ItemSpec);
            driver.Compilation.Module.CreateEmbeddedResource(name, File.ReadAllBytes(er.ItemSpec));
        }

        // Compile is async. Block here so the task reports only after the output is written.
        // A compiler crash on invalid input is reported as a build error, not an unhandled exception.
        try
        {
            driver.Compile().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.LogError($"Compilation failed: {ex.Message}");
            return false;
        }

        foreach (var message in driver.Messages)
        {
            switch (message.Severity)
            {
                case MessageSeverity.Error:
                    Log.LogError(null, null, null,
                        message.Document.Name, message.Range.StartLineNumber, message.Range.StartColumnNumber,
                        message.Range.StartLineNumber, message.Range.StartColumnNumber, message.Text);
                    break;
                case MessageSeverity.Warning:
                    Log.LogWarning(null, null, null,
                        message.Document.Name, message.Range.StartLineNumber, message.Range.StartColumnNumber,
                        message.Range.StartLineNumber, message.Range.StartColumnNumber, message.Text);
                    break;
            }
        }

        // MSBuild treats a task that returns true as success, so report failure when errors were logged.
        return !Log.HasLoggedErrors;
    }
}