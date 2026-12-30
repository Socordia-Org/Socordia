using System.Text.RegularExpressions;
using Xunit;

namespace CompilerCompatibility.Tests;

// A static member is reached with `::`, so a dot after a type name is reported as that, once and at its place.
public class DotOnTypeTests
{
    [Theory]
    [InlineData("    File.WriteAllText(\"probe.txt\", \"hello\");", "File", "WriteAllText")]
    [InlineData("    Console.WriteLine(\"x\");", "Console", "WriteLine")]
    [InlineData("    let p = Path.Combine(\"a\", \"b\");", "Path", "Combine")]
    [InlineData("    println(Math.PI);", "Math", "PI")]
    public void DotAfterATypeName_SuggestsTheStaticAccess(string statement, string type, string member)
    {
        var path = Path.Combine(Path.GetTempPath(), $"dot_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, "import System;\nimport System.IO;\n\nfunc main() {\n" + statement + "\n}");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(path));

        Assert.Matches($@"\.scs:5:\d+ '{type}' is a type; use '{type}::{member}' to reach a static member",
            error.Message);
        Assert.Single(Regex.Matches(error.Message, "is a type;"));
        Assert.DoesNotContain($"{type} not found", error.Message);
        Assert.DoesNotContain($"Function {member} not found", error.Message);
    }
}
