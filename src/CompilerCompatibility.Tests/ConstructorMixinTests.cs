using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ConstructorMixinTests
{
    private static readonly Lazy<Assembly> Compiled = new(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"constructor_mixin_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, """
            public class All includes Constructor {
                static let Shared: i32 = 1;
                let Number: i32;
                let mut __hidden: bool;
                prop Name: string { get; set; }
            }

            public class Fields includes Constructor(use: fields) {
                let Number: i32;
                prop Name: string { get; set; }
            }

            public class Props includes Constructor(use: properties, access: internal) {
                let Number: i32;
                prop Name: string { get; set; }
            }

            public class Car includes Constructor {
                let Color: string;
            }

            public class Audi : Car includes Constructor(access: protected) {
                let Doors: i32;
            }

            public class Person includes Builder {
                static let Total: i32 = 0;
                let Name: string;
                prop Age: i32 { get; set; }
            }

            func build() -> Person {
                return Person.Builder::new().WithName("Ada").WithAge(36).Build();
            }

            public class Plain {
                let Number: i32;
            }

            func main() {
            }
            """);

        try
        {
            return Assembly.LoadFrom(CompilerRunner.CompileWith(
                [path, CompilerRunner.BaseMixinSources.Single(file => Path.GetFileName(file) == "Builder.scs")],
                "--output-type", "Library"));
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static Type TypeOf(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static ConstructorInfo? WithParameters(string name) =>
        TypeOf(name).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .SingleOrDefault(constructor => constructor.GetParameters().Length > 0);

    private static string[] ParameterNames(string name) =>
        WithParameters(name)!.GetParameters().Select(parameter => parameter.Name!).ToArray();

    [Fact]
    public void TakesFieldsAndProperties_WithoutStaticAndInternalFields()
    {
        Assert.Equal(["Number", "Name"], ParameterNames("All"));
    }

    [Fact]
    public void Use_PicksFieldsOrProperties()
    {
        Assert.Equal(["Number"], ParameterNames("Fields"));
        Assert.Equal(["Name"], ParameterNames("Props"));
    }

    [Fact]
    public void Access_SetsTheModifierOfTheConstructor()
    {
        Assert.True(WithParameters("All")!.IsPublic);
        Assert.True(WithParameters("Props")!.IsAssembly);
        Assert.True(WithParameters("Audi")!.IsFamily);
    }

    [Fact]
    public void DerivedClass_PassesTheLeadingArgumentsToItsBase()
    {
        var audi = WithParameters("Audi")!.Invoke(["red", 4]);

        Assert.Equal(["Color", "Doors"], ParameterNames("Audi"));
        Assert.Equal("red", TypeOf("Car").GetField("Color")!.GetValue(audi));
        Assert.Equal(4, TypeOf("Audi").GetField("Doors")!.GetValue(audi));
    }

    [Fact]
    public void Access_WithAnUnknownModifier_IsReported()
    {
        var path = Path.Combine(Path.GetTempPath(), $"constructor_access_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, """
            public class Wrong includes Constructor(access: publik) {
                let Number: i32;
            }

            func main() {
            }
            """);

        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileLibrary(path));
            Assert.Contains("for parameter 'access', but got 'publik'", error.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Builder_SetsFieldsAndPropertiesThroughTheConstructor()
    {
        var person = CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod("build", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal("Ada", TypeOf("Person").GetField("Name")!.GetValue(person));
        Assert.Equal(36, TypeOf("Person").GetProperty("Age")!.GetValue(person));
    }

    [Fact]
    public void WithoutTheMixin_NoConstructorTakesTheFields()
    {
        Assert.Null(WithParameters("Plain"));
    }
}
