using Flo;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace SocordiaC;

// Stages call the rest of the pipeline before returning. Take timestamps between them instead of timing
// HandleAsync, which would count the later stages again. Only a debug compilation installs these callbacks.
internal sealed class CompilationMetrics
{
    private readonly Stopwatch _clock = new();
    private readonly List<(string Phase, TimeSpan Elapsed)> _marks = [];

    public void Start() => _clock.Start();

    public void After(OutputPipelineBuilder<Driver, Driver> pipeline, string phase)
    {
        pipeline.Add((driver, next) => {
            _marks.Add((phase, _clock.Elapsed));
            return next(driver);
        });
    }

    public void Report(TextWriter writer, int sources, int diagnostics)
    {
        var total = _clock.Elapsed;
        var line = new StringBuilder($"Compiler metrics: sources={sources} diagnostics={diagnostics}");
        var previous = TimeSpan.Zero;
        foreach (var (phase, elapsed) in _marks)
        {
            line.Append(CultureInfo.InvariantCulture, $" {phase}={(elapsed - previous).TotalMilliseconds:F3} ms");
            previous = elapsed;
        }

        line.Append(CultureInfo.InvariantCulture, $" total={total.TotalMilliseconds:F3} ms");
        writer.WriteLine(line);
    }
}
