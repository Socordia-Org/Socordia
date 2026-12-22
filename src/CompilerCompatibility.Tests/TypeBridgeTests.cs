using System.Reflection;
using Cilica.AsmIO;
using Socordia.Semantics.Bridging;
using Socordia.Semantics.Symbols;
using Xunit;

namespace CompilerCompatibility.Tests;

public class TypeBridgeTests
{
    private sealed class BridgeModule : IDisposable
    {
        private readonly ModuleResolver _resolver;

        public BridgeModule()
        {
            _resolver = new ModuleResolver();
            _resolver.AddTrustedSearchPaths();
            Module = _resolver.Create("BridgeTests", new Version(1, 0));
            Module.AsmName = new AssemblyName("BridgeTests");
        }

        public ModuleDef Module { get; }
        public ModuleResolver Resolver => _resolver;

        public void Dispose() => _resolver.Dispose();
    }

    [Theory]
    [InlineData("obj")]
    [InlineData("none")]
    [InlineData("bool")]
    [InlineData("u8")]
    [InlineData("u16")]
    [InlineData("u32")]
    [InlineData("u64")]
    [InlineData("i8")]
    [InlineData("i16")]
    [InlineData("i32")]
    [InlineData("i64")]
    [InlineData("f32")]
    [InlineData("f64")]
    [InlineData("char")]
    [InlineData("string")]
    public void MapsEveryPrimitiveNameToPrimTypeAndBack(string name)
    {
        Assert.True(TypeBridge.TryGetPrimType(name, out var type));
        Assert.True(TypeBridge.TryGetPrimitiveName(type, out var roundTrip));
        Assert.Equal(name, roundTrip);

        var symbol = TypeBridge.ToSymbol(type);
        Assert.Equal(name, symbol.Display);
        Assert.Equal(TypeSymbolKind.Primitive, symbol.Kind);
    }

    [Theory]
    [InlineData("f16")]
    [InlineData("decimal")]
    [InlineData("int")]
    [InlineData("I32")]
    [InlineData("")]
    public void LeavesRuntimePrimitivesAndUnknownNamesWithoutPrimType(string name)
    {
        Assert.False(TypeBridge.TryGetPrimType(name, out _));
    }

    [Fact]
    public void LeavesNonSourcePrimTypesWithoutPrimitiveName()
    {
        Assert.False(TypeBridge.TryGetPrimitiveName(PrimType.IntPtr, out _));
        Assert.False(TypeBridge.TryGetPrimitiveName(PrimType.Array, out _));
    }

    [Fact]
    public void ComposesArrayPointerAndByrefSymbolsFromTheirElement()
    {
        Assert.Equal("i32[]", TypeBridge.ToSymbol(PrimType.Int32.CreateArray()).Display);
        Assert.Equal("i32*", TypeBridge.ToSymbol(PrimType.Int32.CreatePointer()).Display);
        Assert.Equal("i32", TypeBridge.ToSymbol(PrimType.Int32.CreateByref()).Display);
    }

    [Fact]
    public void ConvertsDeclaredTypesWithKindNamespaceAndAssembly()
    {
        using var bridge = new BridgeModule();
        var widget = bridge.Module.CreateType("Domain", "Widget", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(object)), []);
        var point = bridge.Module.CreateType("Domain", "Point", TypeAttributes.Public | TypeAttributes.Sealed,
            bridge.Resolver.Import(typeof(ValueType)), []);

        var widgetSymbol = TypeBridge.ToSymbol(widget);
        Assert.Equal("Widget", widgetSymbol.Display);
        Assert.Equal(TypeSymbolKind.Class, widgetSymbol.Kind);
        Assert.Equal("Domain", widgetSymbol.Namespace);
        Assert.Equal("BridgeTests", widgetSymbol.Assembly);

        var pointSymbol = TypeBridge.ToSymbol(point);
        Assert.Equal("Point", pointSymbol.Display);
        Assert.Equal(TypeSymbolKind.Struct, pointSymbol.Kind);
    }

    [Fact]
    public void ConvertsGenericSpecificationsWithTheirArguments()
    {
        using var bridge = new BridgeModule();
        var parameter = new GenericParamType(0, false, "T", GenericParameterAttributes.None, []);
        var box = bridge.Module.CreateType("Domain", "Box`1", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(object)), [parameter]);

        var symbol = TypeBridge.ToSymbol(box.GetSpec([PrimType.Int32]));

        Assert.Equal("Box<i32>", symbol.Display);
        Assert.Equal("Box", symbol.Name);
        Assert.Equal(TypeSymbolKind.Class, symbol.Kind);
        Assert.Equal("Domain", symbol.Namespace);
        Assert.Equal("BridgeTests", symbol.Assembly);
        var argument = Assert.Single(symbol.TypeArguments);
        Assert.Equal("i32", argument.Display);
        Assert.Equal(TypeSymbolKind.Primitive, argument.Kind);
    }

    [Fact]
    public void ConvertsAGenericParameterToItsName()
    {
        var parameter = new GenericParamType(0, false, "T", GenericParameterAttributes.None, []);

        var symbol = TypeBridge.ToSymbol(parameter);

        Assert.Equal("T", symbol.Display);
        Assert.Equal(TypeSymbolKind.Unknown, symbol.Kind);
    }
}
