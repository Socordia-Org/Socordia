using System.Reflection;
using Socordia.Core.CompilerService;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.Core.CompilerService.Templates;
using SocordiaC.Compilation.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

// A mixin declaration becomes a type in the assembly, before the expansion removes the declaration. The type stays
// empty, carries the mixin's template and is marked with MixinAttribute, so a tool finds the mixin and knows which
// kinds of type it fits.
public class MixinTypeTests
{
    // The output gets a namespace of its own, so it can be loaded beside the output of another test that compiles the
    // same way - both would otherwise be one assembly identity.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "marker.scs")],
            "--root-namespace", "MixinTypeTestOut", "--output-type", "Library")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    // The type carries no member the mixin generates - what a mixin contributes is expanded into the types that
    // include it - and it is static, so nothing constructs it and no constructor is generated for it.
    [Fact]
    public void Mixin_BecomesATypeOfItsOwn()
    {
        var mixin = Named("Shout");

        Assert.True(mixin.IsAbstract);
        Assert.True(mixin.IsSealed);

        var member = Assert.Single(mixin.GetMembers(BindingFlags.Public | BindingFlags.NonPublic |
                                                    BindingFlags.Instance | BindingFlags.Static |
                                                    BindingFlags.DeclaredOnly));

        Assert.Equal(MixinTemplateWriter.DescribeName, member.Name);
    }

    [Fact]
    public void MixinType_CarriesTheKindsItFits()
    {
        var attribute = Assert.Single(Named("Shout").GetCustomAttributesData(),
            data => data.AttributeType.Name == "MixinAttribute");

        Assert.Equal("Socordia.Core.CompilerService.MixinAttribute", attribute.AttributeType.FullName);

        // One flags value, because an attribute argument cannot be a list.
        var kinds = Assert.Single(attribute.ConstructorArguments);
        Assert.Equal("Socordia.Core.CompilerService.MixinKinds", kinds.ArgumentType.FullName);

        var expected = MixinKinds.Class | MixinKinds.Struct;
        Assert.Equal((int)expected, Convert.ToInt32(kinds.Value));
    }

    // Without a `for` clause a mixin fits every kind.
    [Fact]
    public void MixinWithoutTargetKinds_FitsEveryKind()
    {
        var attribute = Assert.Single(Named("Tagged").GetCustomAttributesData(),
            data => data.AttributeType.Name == "MixinAttribute");

        Assert.Equal((int)MixinKinds.Any, Convert.ToInt32(Assert.Single(attribute.ConstructorArguments).Value));
    }

    // The marker is added beside the expansion, which still writes the mixin's members into the type that includes it.
    [Fact]
    public void TypeIncludingTheMixin_StillGetsTheMember()
    {
        Assert.NotNull(Named("Pipe").GetMethod("Shout", BindingFlags.Public | BindingFlags.Instance));
    }

    // The type carries the template of the mixin, so a compilation that only references the library can apply it.
    [Fact]
    public void MixinType_CarriesItsTemplate()
    {
        var describe = Named("Shout").GetMethod(MixinTemplateWriter.DescribeName, BindingFlags.Public | BindingFlags.Static);

        var template = Assert.IsType<MixinTemplate>(describe!.Invoke(null, null));

        Assert.Equal("Shout", template.Name);
        Assert.Equal(MixinKinds.Class | MixinKinds.Struct, template.Kinds);

        var member = Assert.Single(template.Members);
        Assert.Equal(MixinMemberKind.Implementation, member.Kind);

        // The code of the member stands in the template as the fragments it is made of, not as one text: `SELF` is a
        // fragment of its own, so the expansion fills it in without searching the code.
        Assert.Contains(member.Body, fragment => fragment is SelfType);
        Assert.Contains("func Shout",
            string.Concat(member.Body.Select(fragment => fragment is Literal literal ? literal.Text : "SELF")),
            StringComparison.Ordinal);

        Assert.NotNull(describe.GetCustomAttribute<TemplateAttribute>());
    }

    // A mixin of a library is applied from the template of its type: the consumer has no source of it, and the library
    // no longer carries the declaration in its MacroLibAttribute.
    [Fact]
    public void MixinOfALibrary_IsAppliedWithoutItsSource()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "library.scs"), "MixinLib");

        var consumer = CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "consumer.scs"), library, "MixinLib",
            "MixinConsumer");

        var pipe = Assembly.LoadFrom(consumer).GetTypes().Single(type => type.Name == "Pipe");

        Assert.NotNull(pipe.GetMethod("Shout", BindingFlags.Public | BindingFlags.Instance));

        // The member below reads the fields of `Pipe`: it is written by the expansion, from the `$fields` and `$code`
        // markers the template carries.
        var instance = Activator.CreateInstance(pipe, 1, "a");

        Assert.Equal("X=1, Name=a", pipe.GetMethod("Text", BindingFlags.Public | BindingFlags.Instance)
            ?.Invoke(instance, null));
    }

    // The library's source attribute is left to the macros: a mixin declaration no longer writes its text there. Its
    // template carries the declaration instead, for tools that show the mixin and map generated members back to it.
    [Fact]
    public void Library_DoesNotCarryTheMixinSource()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "library.scs"), "MixinSourceLib");

        var source = Assembly.LoadFrom(library).GetCustomAttributesData()
            .Where(data => data.AttributeType.Name == "MacroLibAttribute")
            .Select(data => data.ConstructorArguments[0].Value as string ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(source, text => text.Contains("mixin", StringComparison.Ordinal));
    }

    // The declaration a tool shows is built from the template itself, so it starts with the mixin's name.
    [Fact]
    public void MixinType_ShowsItsDeclarationFromTheTemplate()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "library.scs"), "MixinTemplateSourceLib");

        var mixin = Assembly.LoadFrom(library).GetTypes().Single(type => type.Name == "Shout");
        var describe = mixin.GetMethod(MixinTemplateWriter.DescribeName, BindingFlags.Public | BindingFlags.Static);
        var template = Assert.IsType<MixinTemplate>(describe!.Invoke(null, null));

        Assert.StartsWith("mixin Shout", template.ToSource(), StringComparison.Ordinal);
    }
}
