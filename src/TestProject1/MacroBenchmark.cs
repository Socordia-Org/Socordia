using System.Diagnostics;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Macros;

namespace TestProject1;

// Measures the expansion of many macro calls, so a change to the expander can be compared with the time before.
// Run with: dotnet test TestProject1 --filter TestCategory=Benchmark
[TestClass]
public class MacroBenchmark
{
    private const string Macros =
        "macro swap(a: i32, b: i32) { <[ let __tmp = $a; $a = $b; $b = __tmp; ]>; }\n"
        + "macro repeat(count: i32, body: block) { <[ let mut __i = 0; while (__i < $count) { $body; __i = __i + 1; } ]>; }\n"
        + "macro with_lock(target: obj, body: block) { <[ enter($target); try { $body; } finally { leave($target); } ]>; }\n";

    [TestMethod]
    [TestCategory("Benchmark")]
    public void Expand_ThreeThousandCalls()
    {
        var source = new StringBuilder(Macros).Append("func main() { let mut x = 1; let mut y = 2; let o = 0;\n");
        for (var i = 0; i < 1000; i++)
        {
            source.Append("#swap(x, y); #repeat(f()) { let a = 1; } #with_lock(o) { let b = 2; }\n");
        }

        source.Append('}');
        var text = source.ToString();

        // One untimed run, so the timed runs do not include JIT compilation.
        Run(text);

        var watch = Stopwatch.StartNew();
        const int runs = 5;
        for (var i = 0; i < runs; i++)
        {
            Run(text);
        }

        watch.Stop();
        Console.WriteLine($"Expanding 3000 macro calls: {watch.Elapsed.TotalMilliseconds / runs:F1} ms per run");

        var parse = Stopwatch.StartNew();
        var unit = CompilationUnit.FromText(text);
        parse.Stop();
        var expand = Stopwatch.StartNew();
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);
        expand.Stop();
        Console.WriteLine($"  of which parsing the source: {parse.Elapsed.TotalMilliseconds:F1} ms, expanding: {expand.Elapsed.TotalMilliseconds:F1} ms");

        // Twice the calls should take about twice the time. A much larger factor means a step is quadratic.
        foreach (var calls in new[] { 250, 500, 1000, 2000 })
        {
            var sized = new StringBuilder(Macros).Append("func main() { let mut x = 1; let mut y = 2; let o = 0;\n");
            for (var i = 0; i < calls; i++)
            {
                sized.Append("#swap(x, y); #repeat(f()) { let a = 1; } #with_lock(o) { let b = 2; }\n");
            }

            var sizedUnit = CompilationUnit.FromText(sized.Append('}').ToString());
            var sizedWatch = Stopwatch.StartNew();
            var sizedExpander = new MacroExpander(sizedUnit.Messages, isDebug: true);
            sizedExpander.Collect(sizedUnit.Declarations);
            sizedExpander.Expand(sizedUnit.Declarations);
            Console.WriteLine($"  {calls * 3,5} calls: {sizedWatch.Elapsed.TotalMilliseconds:F1} ms");
        }
    }

    private static void Run(string text)
    {
        var unit = CompilationUnit.FromText(text);
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);
        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == Socordia.CodeAnalysis.Parsing.MessageSeverity.Error));
    }
}
