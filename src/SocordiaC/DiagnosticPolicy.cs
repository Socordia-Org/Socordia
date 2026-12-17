using Socordia.CodeAnalysis.Parsing;

namespace SocordiaC;

// Applies the warning levels of the settings to the messages of a compilation, as MSBuild applies them to C#. A warning
// listed in NoWarn is dropped. A warning becomes an error when TreatWarningsAsErrors is set or its ID is listed in
// WarningsAsErrors. Errors and informational messages are never changed, and a warning without an ID (such as a
// failed analyzer) only becomes an error through TreatWarningsAsErrors.
public static class DiagnosticPolicy
{
    public static void Apply(DriverSettings settings, List<Message> messages)
    {
        var noWarn = Ids(settings.NoWarn);
        var warningsAsErrors = Ids(settings.WarningsAsErrors);

        var result = new List<Message>(messages.Count);
        foreach (var message in messages)
        {
            if (message.Severity != MessageSeverity.Warning)
            {
                result.Add(message);
                continue;
            }

            if (message.Code is not null && noWarn.Contains(message.Code))
                continue;

            if (settings.TreatWarningsAsErrors || (message.Code is not null && warningsAsErrors.Contains(message.Code)))
                message.Severity = MessageSeverity.Error;

            result.Add(message);
        }

        messages.Clear();
        messages.AddRange(result);
    }

    // The IDs in a list, trimmed and compared without case, as MSBuild compares them.
    private static HashSet<string> Ids(IEnumerable<string>? values) =>
        new((values ?? []).SelectMany(value => value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
            StringComparer.OrdinalIgnoreCase);
}
