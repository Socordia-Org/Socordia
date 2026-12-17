using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `class Cache<K, V = string>` declares a default type for a type parameter, which a shortened type reference fills in.
public class TypeParameterDefaultTests
{
    [Fact]
    public void TypeParameterDefault_IsWrittenAsAttributeOnTheType()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "type-parameter-default.scs");
        var dll = CompilerRunner.Compile(source, null, null, "TypeParameterDefaultOut");

        var cache = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Cache`2");
        var attribute = Assert.Single(cache.GetCustomAttributesData(),
            data => data.AttributeType.Name == "TypeParameterDefaultAttribute");

        Assert.Equal("V", attribute.ConstructorArguments[0].Value);
        Assert.Equal("string", attribute.ConstructorArguments[1].Value);
    }

    [Fact]
    public void ShortenedTypeReference_CompilesWithTheDefaults()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "type-parameter-default-use.scs");
        var dll = CompilerRunner.Compile(source, null, null, "TypeParameterDefaultUseOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void DefaultThatNamesAnEarlierParameter_ResolvesToIt()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "type-parameter-default-pair.scs");
        var dll = CompilerRunner.Compile(source, null, null, "TypeParameterDefaultPairOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void DefaultThatNamesAnEarlierParameter_IsCheckedAgainstTheResolvedType()
    {
        // `Pair<i32>` is `Pair<i32, i32>`, so it cannot be assigned to `Pair<i32, string>`.
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "type-parameter-default-pair-mismatch.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("Type mismatch", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultFromAnotherAssembly_FillsTheShortenedReference()
    {
        // The library declares `Cache<K, V = string>`; the consumer, in another assembly, writes `Cache<i32>`.
        var library = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "type-parameter-default-lib.scs");
        var libraryDll = CompilerRunner.CompileLibrary(library, "TpdLib");

        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "type-parameter-default-consumer.scs");
        var dll = CompilerRunner.Compile(consumer, libraryDll, "TpdLib", "TpdConsumerOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void MissingRequiredTypeArgument_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "type-parameter-missing-required.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("cannot be inferred here; write them explicitly", ex.Message, StringComparison.Ordinal);
    }
}

