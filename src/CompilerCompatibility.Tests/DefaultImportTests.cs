using System.Reflection;
using Socordia.Core.CompilerService.Templates;
using Xunit;

namespace CompilerCompatibility.Tests;

// Socordia.Base, Socordia.Base.Units, Socordia.Base.Macros and Socordia.Base.Mixins are imported by default, so a
// program that references the base library uses its units, macros and mixins without an `import` or a
// --reference-namespace.
public class DefaultImportTests
{
    private static readonly Lazy<string> BaseLibrary = new(() =>
        CompilerRunner.CompileWith(CompilerRunner.BaseLibrarySources, "--root-namespace", "Socordia.Base",
            "--output-type", "Library"));

    // Loaded once into a context of its own, so it never clashes with a base library another test loads into the default
    // context.
    private static readonly Lazy<Assembly> LoadedBaseLibrary = new(() =>
        new System.Runtime.Loader.AssemblyLoadContext($"base-{Guid.NewGuid():N}", isCollectible: true)
            .LoadFromAssemblyPath(BaseLibrary.Value));

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void BaseLibrary_Compiles()
    {
        Assert.True(File.Exists(BaseLibrary.Value));
    }

    [Fact]
    public void BaseUnit_IsUsableWithoutImport()
    {
        var program = Source("func main() { let d = 12<km>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // The base library carries the squared and cubed units of the length units, and the rules between them.
    [Fact]
    public void BaseAreaUnit_IsUsableWithoutImport()
    {
        var program = Source("func main() { let a = 12<km²>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // Adding one square metre to one square centimetre needs the rule of the base library: without it the two
    // units are different types and the addition is an error.
    [Fact]
    public void BaseAreaUnit_ConvertsWithItsRule()
    {
        var program = Source("func main() { let a = 1<m²>; let b = 1<cm²>; let mixed = a + b; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void BaseVolumeUnit_IsUsableWithoutImport()
    {
        var program = Source("func main() { let v = 3<dm³>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // The astronomical lengths are length units, so they are usable like the others.
    [Fact]
    public void BaseLightYear_IsUsableWithoutImport()
    {
        var program = Source("func main() { let d = 2<ly>; let e = 3<pc>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // Parsec and kilometre have no rule of their own: the conversion runs parsec -> metre -> kilometre, which is the
    // transitive search over the rules of the base library.
    [Fact]
    public void BaseParsec_ConvertsTransitivelyToKilometres()
    {
        var program = Source("func main() { let near = 1<pc>; let close = 1<km>; let sum = near + close; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // A product of one unit with itself is its square, and the square is the one the library declares: `cm * cm` is
    // the library's `cm²`, so it converts to `m²` through the rule of the family.
    [Fact]
    public void BaseSquare_FromAProduct_IsTheDeclaredSquare()
    {
        var program = Source("""
            func squareCentimetresInSquareMetres(): unit m²
            {
                let side: unit cm = 2<cm>;
                let square: unit cm*cm = side * side;
                let area: unit m² = square;
                return area;
            }
            func main() { let a = squareCentimetresInSquareMetres(); }
            """);

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        var context = new System.Runtime.Loader.AssemblyLoadContext($"square-{Guid.NewGuid():N}", isCollectible: true);
        var library = context.LoadFromAssemblyPath(BaseLibrary.Value);
        context.Resolving += (_, name) => name.Name == "Socordia.Base" ? library : null;

        var globals = CompilerRunner.ProgramGlobals(context.LoadFromAssemblyPath(dll));
        var result = globals.GetMethod("squareCentimetresInSquareMetres")!.Invoke(null, null)!;

        // 4 cm² is 0.0004 m².
        Assert.Equal(0.0004, (double)library.GetTypes().Single(type => type.Name == "M2")
            .GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(result)!, 10);
    }

    // A unit group stands for its base unit, and it travels with the library: a consumer can write `unit mass`,
    // `unit length` or `unit pixel` wherever it references the module that declared the group.
    [Fact]
    public void BaseUnitGroupNames_AreUsableInAConsumer()
    {
        var program = Source("""
            func weigh(): unit mass { let two: unit mass = 2<kg>; return two; }
            func measure(): unit length { let twelve: unit length = 12<m>; return twelve; }
            func scale(): unit pixel { let size: unit pixel = 16<px>; return size; }
            func main() { let w = weigh(); let d = measure(); let s = scale(); }
            """);

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        // A group name is the type of its base unit, not a type of its own.
        var context = new System.Runtime.Loader.AssemblyLoadContext($"groups-{Guid.NewGuid():N}", isCollectible: true);
        var library = context.LoadFromAssemblyPath(BaseLibrary.Value);
        context.Resolving += (_, name) => name.Name == "Socordia.Base" ? library : null;
        var globals = CompilerRunner.ProgramGlobals(context.LoadFromAssemblyPath(dll));

        Type LibraryType(string name) => library.GetTypes().Single(type => type.Name == name);

        Assert.Equal(LibraryType("Kg"), globals.GetMethod("weigh")!.ReturnType);
        Assert.Equal(LibraryType("M"), globals.GetMethod("measure")!.ReturnType);
        Assert.Equal(LibraryType("Px"), globals.GetMethod("scale")!.ReturnType);
    }

    // A non-unit type of the program with the name of a referenced base unit does not hide the group name.
    [Fact]
    public void LocalTypeNamedLikeBaseUnit_DoesNotHideUnitGroup()
    {
        var program = Source("""
            class Kg { }
            func weigh(value: unit mass): unit mass { return value; }
            func main() { }
            """);

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        var context = new System.Runtime.Loader.AssemblyLoadContext($"groups-local-{Guid.NewGuid():N}", isCollectible: true);
        var library = context.LoadFromAssemblyPath(BaseLibrary.Value);
        context.Resolving += (_, name) => name.Name == "Socordia.Base" ? library : null;
        var globals = CompilerRunner.ProgramGlobals(context.LoadFromAssemblyPath(dll));

        Assert.Equal(library.GetTypes().Single(type => type.Name == "Kg"), globals.GetMethod("weigh")!.ReturnType);
    }

    // Without the default imports the library is out of reach, so its group names are not types either.
    [Fact]
    public void NoDefaultImports_HidesBaseUnitGroupNames()
    {
        var program = Source("func weigh(): unit mass { let two: unit mass = 2<kg>; return two; }");

        Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value, "--no-default-imports"));
    }

    // The pixel is a unit of the library, but it has no fixed length: no rule ties it to `cm` or `m`, because that
    // would need a pixel density the library does not assume.
    [Fact]
    public void BasePixelUnit_HasNoLengthRule()
    {
        var usable = Source("func main() { let size = 12<px>; let width: unit px = size; }");
        Assert.True(File.Exists(CompilerRunner.CompileWith([usable], "--reference", BaseLibrary.Value)));

        var mixed = Source("func main() { let a = 1<px>; let b = 1<cm>; let c = a + b; }");
        var error = Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([mixed], "--reference", BaseLibrary.Value));

        Assert.Contains("without a conversion rule", error.Message);
    }

    // Every unit carries `MeasureAttribute`; that is the one marker of a unit in the runtime.
    [Fact]
    public void BasePixelUnit_IsMeasuredWithMeasureAttribute()
    {
        _ = CompilerRunner.CompileWith([Source("func main() { let size = 12<px>; }")], "--reference", BaseLibrary.Value);

        var pixel = LoadedBaseLibrary.Value.GetTypes().Single(type => type.Name == "Px");

        Assert.Contains(pixel.GetCustomAttributesData(), data => data.AttributeType.Name == "MeasureAttribute");
    }

    // A prefixed unit of the base library needs no declaration either. The prefixed unit is built in the consumer, and
    // both of its rules reach the unit the library provides: `kW` converts to `W`, `kWh` through `Wh` to `J`.
    [Fact]
    public void BasePrefixedUnit_IsUsableAndConverts()
    {
        var program = Source("""
            func twoKilowattsInWatts(): unit W { let kilowatts: unit kW = 2<kW>; let watts: unit W = kilowatts; return watts; }
            func kilowattsInWatts(a: unit W): unit kW { let kilowatts: unit kW = a; return kilowatts; }
            func oneKilowattHourInJoules(): unit J { let hours: unit kWh = 1<kWh>; let joules: unit J = hours; return joules; }
            func main() { let w = twoKilowattsInWatts(); let k = kilowattsInWatts(2000<W>); let j = oneKilowattHourInJoules(); }
            """);

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        // A separate load context that also finds the library, so the units of the two assemblies meet at run time.
        var context = new System.Runtime.Loader.AssemblyLoadContext($"prefix-{Guid.NewGuid():N}", isCollectible: true);
        var library = context.LoadFromAssemblyPath(BaseLibrary.Value);
        context.Resolving += (_, name) => name.Name == "Socordia.Base" ? library : null;

        var assembly = context.LoadFromAssemblyPath(dll);
        var globals = CompilerRunner.ProgramGlobals(assembly);

        double RawOf(string method, object? argument = null)
        {
            var result = globals.GetMethod(method)!.Invoke(null, argument is null ? null : [argument])!;

            return (double)result.GetType()
                .GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
                .GetValue(result)!;
        }

        Assert.Equal(2000.0, RawOf("twoKilowattsInWatts"), 10);
        Assert.Equal(3600000.0, RawOf("oneKilowattHourInJoules"), 10);

        // The library's `W` reaches the consumer's `kW` through the rule the prefix pass built there.
        var watt = library.GetTypes().Single(type => type.Name == "W");
        Assert.Equal(2.0, RawOf("kilowattsInWatts", Activator.CreateInstance(watt, [2000.0])), 10);
    }

    [Fact]
    public void BaseMacro_IsUsableWithoutImport()
    {
        var program = Source("func main() { #guard(true) { println(\"ok\"); } }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // `assert` takes a message but declares a default for it, so a check without a message compiles.
    [Fact]
    public void BaseMacro_WithADefaultArgument_IsUsable()
    {
        var program = Source("func check(value: i32) { #assert(value == 1); }\nfunc main() { }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // The mixins of the base library travel as the templates their types carry, so a program that references the
    // library includes them without compiling the library's sources again — and without an `import`, because the
    // mixin module is imported by default like the other modules of the library.
    [Fact]
    public void BaseMixin_IsUsableThroughTheReference()
    {
        var program = Source("""
            public class Point includes Equality, Hashing, Comparable, Copy
            {
                let X: i32;
                let Y: i32;
            }

            func main() { }
            """);

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        // A separate load context, so the identity of the output does not clash with another test's output.
        var context = new System.Runtime.Loader.AssemblyLoadContext($"mixins-{Guid.NewGuid():N}", isCollectible: true);
        var point = context.LoadFromAssemblyPath(dll).GetTypes().Single(type => type.Name == "Point");

        Assert.Contains("Equals", point.GetMethods().Select(method => method.Name));
        Assert.Contains("GetHashCode", point.GetMethods().Select(method => method.Name));
        Assert.Contains("CompareTo", point.GetMethods().Select(method => method.Name));
        Assert.Contains("Copy", point.GetMethods().Select(method => method.Name));
    }

    // Every mixin of the library carries a template, so a consumer has no need of the declaration's source.
    [Fact]
    public void BaseLibrary_EveryMixinCarriesATemplate()
    {
        var mixins = LoadedBaseLibrary.Value.GetTypes()
            .Where(type => type.GetCustomAttributesData()
                .Any(data => data.AttributeType.Name == "MixinAttribute"))
            .ToList();

        Assert.NotEmpty(mixins);

        foreach (var mixin in mixins)
        {
            var describe = mixin.GetMethod("Describe", BindingFlags.Public | BindingFlags.Static);

            var template = Assert.IsType<MixinTemplate>(describe?.Invoke(null, null));

            Assert.Equal(mixin.Name, template.Name);
        }
    }

    [Fact]
    public void BaseLibrary_StoresOnlyMacroDeclarations()
    {
        var source = SocordiaC.MacroLibReader.Read(BaseLibrary.Value);

        Assert.NotNull(source);
        Assert.Contains("macro unless", source);
        Assert.Contains("@BuiltIn(\"defer\")", source);

        // A mixin travels as the type its declaration compiles to, so the attribute holds no source of it.
        Assert.DoesNotContain("mixin Equality", source);

        // Everything else of the library is compiled already, so it is not stored again.
        Assert.DoesNotContain("unit km", source);
        Assert.DoesNotContain("rules for", source);
        Assert.DoesNotContain("public class", source);
    }

    [Fact]
    public void ReferencedLibrary_IsNotLockedAfterReadingMacros()
    {
        var copy = Path.Combine(Path.GetTempPath(), $"base_{Guid.NewGuid():N}.dll");
        File.Copy(BaseLibrary.Value, copy);
        var program = Source("func main() { #guard(true) { println(\"ok\"); } }");

        CompilerRunner.CompileWith([program], "--reference", copy);
        _ = SocordiaC.MacroLibReader.Read(copy);

        File.Delete(copy);
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public void TypeAlias_ResolvesInVariableDeclaration()
    {
        var program = Source("using g as f64;\nfunc main() { let m: g = 2.5; }");

        var dll = CompilerRunner.CompileWith([program]);

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void TypeAliasNamedLikePrimitive_ResolvesInTypeExpression()
    {
        var program = Source("class Marker { static func Value() -> string { return \"ok\"; } }\n" +
            "using i32 as Marker;\nfunc main() { let value: string = i32::Value(); print(value); }");

        var dll = CompilerRunner.CompileWith([program]);

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void NoDefaultImports_HidesBaseUnits()
    {
        var program = Source("func main() { let d = 12<km>; }");

        Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value, "--no-default-imports"));
    }
}
