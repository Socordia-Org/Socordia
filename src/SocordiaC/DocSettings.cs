namespace SocordiaC;

public sealed class DocSettings : DriverSettings
{
    // `xml` writes one XML documentation file (Phase 19); `html` writes static API pages into a directory (Phase 19.1).
    [CommandLine.Option("format", Default = "xml", HelpText = "Documentation format: xml or html.")]
    public string Format { get; set; } = "xml";

    [CommandLine.Option("output", Required = true, HelpText = "Output file for XML documentation or output directory for HTML pages.")]
    public string? Output { get; set; }
}
