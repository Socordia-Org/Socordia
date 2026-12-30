using Xunit;

namespace CompilerCompatibility.Tests;

// The build lists references in no dependency order: the test SDK names the extensions of its platform before the
// platform itself.
public class ReferenceOrderTests
{
    [Fact]
    public void Library_MayBeListedBeforeItsDependency()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"order_{Guid.NewGuid():N}")).FullName;
        var platform = Compile(directory, "Platform", "public class Animal { }");
        var extension = Compile(directory, "Extension", """
            import Platform;

            public class Dog : Animal { }
            """, "--reference", platform);

        var consumer = Compile(directory, "Consumer", "public class Empty { }",
            "--reference", extension, platform);

        Assert.True(File.Exists(consumer));
    }

    private static string Compile(string directory, string name, string text, params string[] arguments)
    {
        var source = Path.Combine(directory, name + ".scs");
        File.WriteAllText(source, text);

        return CompilerRunner.CompileTo([source], Path.Combine(directory, name + ".dll"),
            [.. arguments, "--output-type", "Library", "--root-namespace", name]);
    }
}
