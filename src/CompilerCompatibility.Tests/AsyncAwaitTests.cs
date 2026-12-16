using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `async func` and `await` map to the .NET 11 runtime-async ABI: the method carries MethodImplAttributes.Async and
// returns Task/Task<T>/ValueTask/ValueTask<T>, while `await` calls AsyncHelpers.Await. The feature requires at least
// target framework net11.0.
public class AsyncAwaitTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", name);
    private static string ErrorFixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", name);

    [Fact]
    public async Task AsyncAwait_CompilesAndRunsOnNet11()
    {
        var ns = $"AsyncOut{Guid.NewGuid():N}";
        var dll = CompilerRunner.CompileWith([Fixture("async-await.scs")], "--root-namespace", ns);
        var globals = Assembly.LoadFrom(dll).GetType($"{ns}.Globals")!;

        var addOne = globals.GetMethod("addOne")!;
        Assert.True((addOne.GetMethodImplementationFlags() & MethodImplAttributes.Async) != 0);
        Assert.Equal(43, await (Task<int>)addOne.Invoke(null, [1])!);

        Assert.Equal(42, await (Task<int>)globals.GetMethod("fortyTwo")!.Invoke(null, null)!);
        Assert.Equal(5, await (Task<int>)globals.GetMethod("waitAndReturn")!.Invoke(null, [5])!);
        await (Task)globals.GetMethod("waitOnly")!.Invoke(null, null)!;
        await (ValueTask)globals.GetMethod("valueTaskOnly")!.Invoke(null, null)!;
        Assert.Equal(7, await (ValueTask<int>)globals.GetMethod("valueTaskResult")!.Invoke(null, null)!);
    }

    [Fact]
    public void AsyncAwait_BelowMinimumTargetFramework_IsCompilerError()
    {
        var fixture = ErrorFixture("async-target-framework.scs");

        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith(
            [fixture], "--output-type", "Library", "--target-framework", "net10.0"));

        Assert.Contains("async/await requires target framework net11.0 or later (current target framework: net10.0).", ex.Message);
    }

    [Fact]
    public void AsyncAwait_WithExplicitNet11TargetFramework_Compiles()
    {
        var fixture = ErrorFixture("async-target-framework.scs");

        var dll = CompilerRunner.CompileWith(
            [fixture], "--output-type", "Library", "--target-framework", "net11.0");

        Assert.True(File.Exists(dll));
    }

    // A language version selects the features it allows: latest hides experimental ones, a number hides features that
    // first appear later, and experimental shows everything.
    [Fact]
    public void LanguageVersion_SelectsFeaturesByTier()
    {
        var stable = new SocordiaC.Compilation.LanguageFeature("stable", new SocordiaC.Compilation.TargetFrameworkVersion(11, 0), 2);
        var preview = new SocordiaC.Compilation.LanguageFeature("preview", new SocordiaC.Compilation.TargetFrameworkVersion(11, 0), 2, Experimental: true);

        Assert.True(SocordiaC.Compilation.LanguageVersion.Latest.Allows(stable));
        Assert.False(SocordiaC.Compilation.LanguageVersion.Latest.Allows(preview));
        Assert.True(SocordiaC.Compilation.LanguageVersion.Experimental.Allows(preview));
        Assert.True(new SocordiaC.Compilation.LanguageVersion(SocordiaC.Compilation.LanguageVersionKind.Number, 2).Allows(stable));
        Assert.False(new SocordiaC.Compilation.LanguageVersion(SocordiaC.Compilation.LanguageVersionKind.Number, 1).Allows(stable));
    }

    [Fact]
    public void LanguageVersion_RejectsUnknownText()
    {
        Assert.False(SocordiaC.Compilation.LanguageVersion.TryParse("banana", out _));
        Assert.False(SocordiaC.Compilation.LanguageVersion.TryParse("0", out _));
        Assert.True(SocordiaC.Compilation.LanguageVersion.TryParse("experimental", out var version));
        Assert.Equal(SocordiaC.Compilation.LanguageVersionKind.Experimental, version.Kind);
    }

    [Fact]
    public void InvalidLanguageVersion_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith(
            [Fixture("async-await.scs")], "--output-type", "Library", "--lang-version", "banana"));

        Assert.Contains("Unsupported language version 'banana'", ex.Message);
    }

    [Fact]
    public void InvalidTargetFrameworkMoniker_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith(
            [Fixture("async-await.scs")], "--output-type", "Library", "--target-framework", "banana"));

        Assert.Contains("Unsupported target framework 'banana'", ex.Message);
    }

    [Fact]
    public void Await_OutsideAsyncFunction_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(ErrorFixture("await-outside-async.scs")));

        Assert.Contains("'await' can only be used inside an async function", ex.Message);
    }

    [Fact]
    public void AsyncFunction_WithInvalidReturnType_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(ErrorFixture("async-invalid-return.scs")));

        Assert.Contains("An async function must return Task, Task<T>, ValueTask or ValueTask<T>", ex.Message);
    }

    [Fact]
    public void Await_OfNonTaskValue_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(ErrorFixture("await-non-task.scs")));

        Assert.Contains("Cannot await a value of type", ex.Message);
    }

    [Fact]
    public void AsyncTaskFunction_ReturningValue_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(ErrorFixture("async-task-return-value.scs")));

        Assert.Contains("An async function returning Task or ValueTask cannot return a value", ex.Message);
    }

    [Fact]
    public void AsyncTaskResultFunction_ReturningNothing_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(ErrorFixture("async-task-result-no-value.scs")));

        Assert.Contains("An async function returning Task<T> or ValueTask<T> must return a value", ex.Message);
    }

    [Fact]
    public void AsyncFunction_WithoutBody_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(ErrorFixture("async-without-body.scs")));

        Assert.Contains("An async function must have a body", ex.Message);
    }

    [Fact]
    public void AsyncModifier_OnNonFunction_IsCompilerError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(ErrorFixture("async-modifier-non-function.scs")));

        Assert.Contains("'async' can only be used on functions", ex.Message);
    }
}
