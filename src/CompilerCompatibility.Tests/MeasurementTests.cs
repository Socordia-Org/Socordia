using Socordia.Core.Units;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Xunit;

namespace CompilerCompatibility.Tests;

// Use a fresh runtime per test. Several fixtures declare the same units in different assemblies.
public sealed class MeasurementTests : IDisposable
{
    private readonly AssemblyLoadContext _context = new(null, isCollectible: true);
    private readonly Type _measurement;

    public MeasurementTests()
    {
        var runtime = _context.LoadFromAssemblyPath(typeof(Measurement).Assembly.Location);
        _measurement = runtime.GetType(typeof(Measurement).FullName!, throwOnError: true)!;
    }

    public void Dispose() => _context.Unload();

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", name + ".scs");

    private Assembly Load(string dll)
    {
        var assembly = _context.LoadFromAssemblyPath(dll);
        RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
        return assembly;
    }

    private object Parse(string text) =>
        _measurement.GetMethod(nameof(Measurement.Parse))!.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [text], null)!;

    [Fact]
    public void UnitsAreRegisteredBeforeUserInitializers_AndIntegerLiteralsStillWork()
    {
        var assembly = Load(CompilerRunner.Compile(Fixture("unit-measurement-parse")));
        var globals = CompilerRunner.ProgramGlobals(assembly);
        var literal = globals.GetMethod("literal")!.Invoke(null, null)!;
        Assert.Equal("kg", literal.GetType().GetField("ParseSymbol")!.GetRawConstantValue());
        Assert.Equal(11d, literal.GetType().GetField("value__")!.GetValue(literal));
        Assert.Equal(11d, globals.GetMethod("amount")!.Invoke(null, null));
        Assert.Equal("kg", globals.GetMethod("symbol")!.Invoke(null, null));
        Assert.Equal(_measurement, globals.GetMethod("readWeight")!.ReturnType);

        // No signature names this unit. The compiler creates it while compiling the product.
        var product = globals.GetMethod("product")!.Invoke(null, null)!;
        var symbol = product.GetType().GetField("Name")!.GetRawConstantValue();
        Assert.Equal("Kg_Times_S", symbol);
        Assert.Equal(symbol, product.GetType().GetField("ParseSymbol")!.GetRawConstantValue());
        Assert.Equal($"6 {symbol}", Parse($"6{symbol}").ToString());
    }

    [Fact]
    public void AReferencedLibraryRegistersTheWrittenSymbolsIncludingPrefixes()
    {
        var library = CompilerRunner.Compile(Fixture("unit-prefix"), null, null, "Power");
        var program = CompilerRunner.Compile(Fixture("unit-measurement-parse"), library, "Power", null);
        var power = _context.LoadFromAssemblyPath(library);
        var read = CompilerRunner.ProgramGlobals(Load(program)).GetMethod("readWeight")!;
        Assert.Equal("2 kW", read.Invoke(null, ["2 kW"])!.ToString());
        RuntimeHelpers.RunModuleConstructor(power.ManifestModule.ModuleHandle);

        string[] symbols = ["W", "kW", "mW", "MW"];
        foreach (var symbol in symbols)
            Assert.Equal($"1 {symbol}", read.Invoke(null, [$"1 {symbol}"])!.ToString());
        Assert.Throws<FormatException>(() => Parse("1 KiloWatt"));
    }

    [Fact]
    public void ABaseUnitAcceptsInvariantNumbersAndOptionalSpace()
    {
        var mass = CompilerRunner.BaseLibrarySources.Single(path => Path.GetFileName(path) == "Mass.scs");
        Load(CompilerRunner.CompileLibrary(mass));
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal("11 kg", Parse("11 kg").ToString());
            Assert.Equal("-1.25 kg", Parse("  -1.25kg  ").ToString());
            Assert.Equal("50 g", Parse("+.5e2\tg").ToString());
            string[] invalid = ["", "11", "kg", "1,2 kg", "11 KG", "11 kg extra", "NaN kg", "1e999 kg"];
            foreach (var input in invalid)
                Assert.Throws<FormatException>(() => Parse(input));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void DuplicateSymbolsDoNotSilentlyPickTheLastLibrary()
    {
        var first = Load(CompilerRunner.CompileLibrary(Fixture("unit"), "First"));
        var unit = first.GetTypes().Single(type => type.GetField("ParseSymbol") is not null);
        _measurement.GetMethod(nameof(Measurement.Register))!.Invoke(null, ["cm", unit]);
        Assert.Equal("2 cm", Parse("2 cm").ToString());

        Load(CompilerRunner.CompileLibrary(Fixture("unit"), "Second"));
        Assert.Contains("cm", Assert.Throws<AmbiguousMatchException>(() => Parse("2 cm")).Message);
    }
}
