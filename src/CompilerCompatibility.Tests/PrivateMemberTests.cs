using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A private member belongs to its type: its class and implement blocks reach it, nothing else does.
public class PrivateMemberTests
{
    private const string Vault = """
        public class Vault {
            private let Secret: i32;
            private static let Count: i32 = 1;
            public let Label: i32;
            constructor(s: i32) { Secret = s; Label = s; }
            private func Hidden() -> i32 { return Secret; }
        }

        """;

    [Theory]
    [InlineData("func main() { let v = Vault::new(5); println(v.Secret); }")]
    [InlineData("func main() { let v: Vault = Vault::new(5); println(v.Secret); }")]
    [InlineData("func read(v: Vault) -> i32 { return v.Secret; }\nfunc main() { }")]
    [InlineData("func main() { println(Vault::new(5).Secret); }")]
    [InlineData("func main() { println(Vault::Count); }")]
    [InlineData("func main() { let v = Vault::new(5); println(v.Hidden()); }")]
    [InlineData("public class Other { public func Read(v: Vault) -> i32 { return v.Secret; } }\nfunc main() { }")]
    [InlineData("func main() { let v = Vault::new(5); let read: Func<i32> = () => v.Secret; }")]
    public void AccessFromOutside_IsReported(string program)
    {
        AssertReported(Vault + program);
    }

    [Theory]
    [InlineData("class Safe { private prop Code: i32 -> 1; }\nfunc main() { println(Safe::new().Code); }")]
    [InlineData("class Safe { private constructor() { } }\nfunc main() { let s = Safe::new(); }")]
    [InlineData("class Safe { private let Code: i32; }\nclass Sub : Safe { public func Read() -> i32 { return self.Code; } }\nfunc main() { }")]
    public void OtherPrivateMembers_AreReported(string program)
    {
        AssertReported(program);
    }

    [Fact]
    public void ImplementBlockAndLambdas_ReachThePrivateMembers()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(Source("import System;\n" + Vault + """
            implement Vault {
                public func Same(other: Vault) -> i32 { return other.Secret; }

                public func Deferred() -> i32 {
                    let vault = self;
                    let read: Func<i32> = () => vault.Secret;
                    return read();
                }

                public func Calls() -> i32 {
                    let vault = self;
                    let call: Func<i32> = () => vault.Hidden() + Vault::Count;
                    return call();
                }
            }

            func probe() -> i32 { let v = Vault::new(5); return v.Same(v) + v.Deferred() + v.Label + v.Calls(); }

            func main() { }
            """)));

        Assert.Equal(21, CompilerRunner.ProgramGlobals(assembly).GetMethod("probe")!.Invoke(null, null));

        var field = assembly.GetTypes().Single(type => type.Name == "Vault")
            .GetField("Secret", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True(field!.IsAssembly);
    }

    [Theory]
    [InlineData("func read(v: Vault) -> i32 { return v.Secret; }")]
    [InlineData("func read() -> i32 { return Vault::Count; }")]
    [InlineData("func read(v: Vault) -> i32 { return v.Hidden(); }")]
    [InlineData("implement Vault { public func Peek() -> i32 { return self.Secret; } }")]
    public void AccessFromAnotherAssembly_IsRejected(string program)
    {
        var library = CompilerRunner.CompileWith([Source(Vault)],
            "--output-type", "Library", "--root-namespace", "Safe");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith(
            [Source("import Safe;\n" + program)], "--output-type", "Library", "--reference", library));

        Assert.Contains("SOC039", error.Message);
    }

    [Fact]
    public void Error_NamesTheLineOfTheAccess()
    {
        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(Source(
            Vault + "func main() {\n    let v = Vault::new(5);\n    println(v.Secret);\n}")));

        Assert.Matches(@"\.scs:10:\d+ SOC039", error.Message);
    }

    private static void AssertReported(string program)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => CompilerRunner.Compile(Source("import System;\n" + program)));

        Assert.Contains("SOC039", error.Message);
    }

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"private_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }
}
