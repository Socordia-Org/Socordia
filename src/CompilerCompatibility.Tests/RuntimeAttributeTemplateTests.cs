using System.Reflection;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;
using Xunit;

namespace CompilerCompatibility.Tests;

public class RuntimeAttributeTemplateTests
{
    [AttributeUsage(AttributeTargets.Class)]
    private sealed class ExampleAttribute(string name) : Attribute
    {
        public string Name { get; } = name;
    }

    [Example("cached")]
    private sealed class ExampleType;

    public sealed class MixinTypeTemplateSample
    {
        [Template]
        public static MixinTemplate Describe()
        {
            var builder = new MixinTemplateBuilder();
            builder.Name("Cached");
            builder.Kinds((int)MixinKinds.Any);
            builder.Member((int)MixinMemberKind.Function);
            builder.Literal("func Cached() -> i32 { return 1; }");
            return builder.Build();
        }
    }

    [Fact]
    public void RuntimeAttribute_FromType_FindsConstructorAndNamedArguments()
    {
        var attribute = Assert.IsType<ExampleAttribute>(
            typeof(ExampleType).GetCustomAttribute<ExampleAttribute>());
        Assert.Equal("cached", attribute.Name);

        var runtime = RuntimeAttribute.Find(typeof(ExampleType), "ExampleAttribute");

        Assert.NotNull(runtime);
        Assert.Equal("cached", runtime!.GetArgument(0));
    }

    [Fact]
    public void RuntimeTemplate_FromType_ReadsMixinTemplateAndCachesIt()
    {
        var type = typeof(MixinTypeTemplateSample);
        var first = RuntimeTemplate.FromType(type);
        var second = RuntimeTemplate.FromType(type);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Equal("Cached", first!.Name);
    }

    [Fact]
    public void RuntimeTemplate_FindAndFromAssembly_ReturnConsistentTemplates()
    {
        var assembly = typeof(MixinTypeTemplateSample).Assembly;
        var templates = RuntimeTemplate.FromAssembly(assembly);
        var found = RuntimeTemplate.Find(assembly, "Cached");

        Assert.Contains(templates, template => template.Name == "Cached");
        Assert.NotNull(found);
        Assert.Equal("Cached", found!.Name);
    }

    [Fact]
    public void RuntimeTemplate_FromUnknownType_ReturnsNull()
    {
        Assert.Null(RuntimeTemplate.FromType(typeof(string)));
    }
}
