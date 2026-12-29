using System.Reflection;
using Cilica.AsmIO;
using Cilica.IR;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Bridging;
using Socordia.Semantics.Symbols;
using Socordia.Semantics.Types;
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
        Assert.Equal("mut i32[]", TypeBridge.ToSymbol(PrimType.Int32.CreateArray()).Display);
        var pointer = TypeBridge.ToSymbol(PrimType.Int32.CreatePointer());
        Assert.Equal("i32*", pointer.Display);
        Assert.Equal(TypeSymbolKind.Pointer, pointer.Kind);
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

    // `ReadonlyPointer<T>` holds a `T*`, so its specification over `i32` carries a pointer to `i32` in its field. Its
    // symbol has the kind of its own, not the plain struct kind, so the semantic model can tell it apart.
    [Fact]
    public void ConvertsReadonlyPointerSpecificationAsAStructWithItsArgument()
    {
        using var bridge = new BridgeModule();
        var parameter = new GenericParamType(0, false, "T", GenericParameterAttributes.None, []);
        var pointer = bridge.Module.CreateType("Socordia.Base.Values", "ReadonlyPointer`1", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(ValueType)), [parameter]);

        var symbol = TypeBridge.ToSymbol(pointer.GetSpec([PrimType.Int32]));

        Assert.Equal("ReadonlyPointer<i32>", symbol.Display);
        Assert.Equal(TypeSymbolKind.ReadonlyPointer, symbol.Kind);
        Assert.Equal("Socordia.Base.Values", symbol.Namespace);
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
    public void MapsEveryPrimitiveSymbolBackToItsPrimType(string name)
    {
        using var bridge = new BridgeModule();
        Assert.True(TypeBridge.TryGetPrimType(name, out var expected));

        Assert.True(TypeBridge.TryGetType(new TypeSymbol(name, TypeSymbolKind.Primitive), bridge.Module, out var type));
        Assert.Equal(expected, type);
    }

    [Theory]
    [InlineData("f16")]
    [InlineData("decimal")]
    public void MapsRuntimePrimitiveSymbolsToTheirRuntimeTypes(string name)
    {
        using var bridge = new BridgeModule();

        Assert.True(TypeBridge.TryGetType(new TypeSymbol(name, TypeSymbolKind.Primitive), bridge.Module, out var type));
        Assert.NotNull(type);
        Assert.Equal(PrimitiveTypeNames.ClrTypeName(name), type!.Name);
    }

    [Fact]
    public void RejectsUnknownSymbolsAndMalformedTypeArguments()
    {
        using var bridge = new BridgeModule();

        Assert.False(TypeBridge.TryGetType(new TypeSymbol(""), bridge.Module, out _));
        Assert.False(TypeBridge.TryGetType(new TypeSymbol("int"), bridge.Module, out _));
        Assert.False(TypeBridge.TryGetType(new TypeSymbol("Missing"), bridge.Module, out _));
        Assert.False(TypeBridge.TryGetType(new TypeSymbol("Missing[]"), bridge.Module, out _));
        Assert.False(TypeBridge.TryGetType(new TypeSymbol("Box<Missing>", @namespace: "Domain"), bridge.Module, out _));
    }

    [Fact]
    public void RoundTripsDeclaredTypesByNamespaceAndQualifiedName()
    {
        using var bridge = new BridgeModule();
        var widget = bridge.Module.CreateType("Domain", "Widget", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(object)), []);

        Assert.True(TypeBridge.TryGetType(TypeBridge.ToSymbol(widget), bridge.Module, out var bySymbol));
        Assert.Same(widget, bySymbol);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("Domain.Widget"), bridge.Module, out var byQualifiedName));
        Assert.Same(widget, byQualifiedName);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("Widget"), bridge.Module, out var bySimpleName));
        Assert.Same(widget, bySimpleName);
    }

    [Fact]
    public void RoundTripsGenericDefinitionsSpecificationsAndParameters()
    {
        using var bridge = new BridgeModule();
        var parameter = new GenericParamType(0, false, "T", GenericParameterAttributes.None, []);
        var box = bridge.Module.CreateType("Domain", "Box`1", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(object)), [parameter]);
        var specification = box.GetSpec([PrimType.Int32]);

        Assert.True(TypeBridge.TryGetType(TypeBridge.ToSymbol(box), bridge.Module, out var definition));
        Assert.Same(box, definition);

        Assert.True(TypeBridge.TryGetType(TypeBridge.ToSymbol(specification), bridge.Module, out var bySymbol));
        var bySymbolSpec = Assert.IsType<TypeSpec>(bySymbol);
        Assert.Same(box, bySymbolSpec.Definition);
        Assert.Equal(PrimType.Int32, Assert.Single(bySymbolSpec.GenericParams));

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("Box<i32>", @namespace: "Domain"), bridge.Module, out var byText));
        var byTextSpec = Assert.IsType<TypeSpec>(byText);
        Assert.Same(box, byTextSpec.Definition);
        Assert.Equal(PrimType.Int32, Assert.Single(byTextSpec.GenericParams));

        Assert.True(TypeBridge.TryGetType(TypeBridge.ToSymbol(parameter), bridge.Module, new[] { parameter },
            out var roundTripParameter));
        Assert.Same(parameter, roundTripParameter);

        Assert.False(TypeBridge.TryGetType(TypeBridge.ToSymbol(parameter), bridge.Module, out _));
    }

    [Fact]
    public void ResolvesLibraryTypesByClrTypeAndByQualifiedName()
    {
        using var bridge = new BridgeModule();
        var imported = bridge.Resolver.Import(typeof(List<int>));

        var byClrType = new TypeSymbol("List<i32>", TypeSymbolKind.LibraryType, "System.Collections.Generic",
            "System.Private.CoreLib", [new TypeSymbol("i32", TypeSymbolKind.Primitive)], typeof(List<int>));
        Assert.True(TypeBridge.TryGetType(byClrType, bridge.Module, out var fromClr));
        Assert.Equal(imported, fromClr);

        Assert.True(TypeBridge.TryGetType(TypeBridge.ToSymbol(imported), bridge.Module, out var fromSymbol));
        Assert.Equal(imported, fromSymbol);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("System.Collections.Generic.List<i32>"), bridge.Module,
            out var fromName));
        var fromNameSpec = Assert.IsType<TypeSpec>(fromName);
        Assert.Equal("List`1", fromNameSpec.Definition.Name);
        Assert.Equal(PrimType.Int32, Assert.Single(fromNameSpec.GenericParams));
    }

    [Fact]
    public void ResolvesASimpleSymbolInTheModuleRootNamespaceBeforeOtherNamespaces()
    {
        using var bridge = new BridgeModule();
        var inRoot = bridge.Module.CreateType(bridge.Module.ModName, "Widget", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(object)), []);
        bridge.Module.CreateType("Domain", "Widget", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(object)), []);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("Widget"), bridge.Module, out var type));
        Assert.Same(inRoot, type);
        Assert.Same(inRoot, TypeLookup.FindSimple(bridge.Module, bridge.Module.ModName, null, "Widget", []));
    }

    [Fact]
    public void ResolvesALibraryTypeOnlyThroughItsNamespaceLikeTheSharedLookup()
    {
        using var bridge = new BridgeModule();
        var builder = bridge.Resolver.Import(typeof(System.Text.StringBuilder));

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("StringBuilder", @namespace: "System.Text"), bridge.Module,
            out var found));
        Assert.Same(builder, found);
        Assert.Same(builder, TypeLookup.FindInReferences(bridge.Module, ["System.Text"], "StringBuilder"));

        Assert.False(TypeBridge.TryGetType(new TypeSymbol("StringBuilder", @namespace: "Domain"), bridge.Module,
            out _));
    }

    [Fact]
    public void RebuildsComposedTypesFromTheirDisplay()
    {
        using var bridge = new BridgeModule();
        var box = bridge.Module.CreateType("Domain", "Box`1", TypeAttributes.Public,
            bridge.Resolver.Import(typeof(object)),
            [new GenericParamType(0, false, "T", GenericParameterAttributes.None, [])]);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("i32[]"), bridge.Module, out var array));
        Assert.True(ConversionRules.IsImmutableArray(array, out var arrayElement));
        Assert.Equal(PrimType.Int32, arrayElement);
        Assert.Equal("i32[]", TypeBridge.ToSymbol(array).Display);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("mut i32[]"), bridge.Module, out var mutableArray));
        Assert.Equal(PrimType.Int32.CreateArray(), mutableArray);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("i32*"), bridge.Module, out var pointer));
        Assert.Equal(PrimType.Int32.CreatePointer(), pointer);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("i32[,]"), bridge.Module, out var multiDimensional));
        var mdArray = Assert.IsType<MDArrayType>(multiDimensional);
        Assert.Equal(2, mdArray.Rank);
        Assert.Equal(PrimType.Int32, mdArray.ElemType);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("Box<i32>[]"), bridge.Module, out var genericArray));
        Assert.True(ConversionRules.IsImmutableArray(genericArray, out var genericElement));
        Assert.IsType<TypeSpec>(genericElement);
        Assert.Equal("Box<i32>[]", TypeBridge.ToSymbol(genericArray).Display);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("mut Box<i32>[]"), bridge.Module, out var genericMutable));
        var arrayType = Assert.IsType<ArrayType>(genericMutable);
        Assert.IsType<TypeSpec>(arrayType.ElemType);
    }

    private static TypeDef CreateAnonymousUnion(BridgeModule bridge, params TypeDesc[] members)
    {
        var union = bridge.Module.CreateType(DisjunctionTypeNames.AnonymousNamespace,
            DisjunctionTypeNames.AnonymousName(members.Select(member => member.Name)),
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            bridge.Resolver.Import(typeof(ValueType)), []);
        union.GetCustomAttribs(false).Add(new CustomAttrib(
            bridge.Resolver.Import(typeof(System.Runtime.CompilerServices.UnionAttribute)).FindMethod(".ctor")));

        foreach (var member in members)
        {
            union.CreateMethod(".ctor", new TypeSig(PrimType.Void),
                [new ParamDef(new TypeSig(union.CreateByref()), "this"), new ParamDef(new TypeSig(member), "value")],
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        }

        return union;
    }

    [Fact]
    public void ConvertsAnonymousUnionsToDisjunctionSymbolsWithTheirMembers()
    {
        using var bridge = new BridgeModule();
        var union = CreateAnonymousUnion(bridge, PrimType.String, PrimType.Int32);

        var symbol = TypeBridge.ToSymbol(union);

        Assert.Equal("i32 | string", symbol.Display);
        Assert.Equal("i32 | string", symbol.Name);
        Assert.Equal(TypeSymbolKind.Disjunction, symbol.Kind);
        Assert.Equal(DisjunctionTypeNames.AnonymousNamespace, symbol.Namespace);
        Assert.Equal("BridgeTests", symbol.Assembly);
        Assert.Equal(new[] { "i32", "string" }, symbol.Members.Select(member => member.Display));
        Assert.All(symbol.Members, member => Assert.Equal(TypeSymbolKind.Primitive, member.Kind));
    }

    [Fact]
    public void ConvertsNestedAnonymousUnionsWithParenthesizedMembers()
    {
        using var bridge = new BridgeModule();
        var inner = CreateAnonymousUnion(bridge, PrimType.Int32, PrimType.String);
        var outer = CreateAnonymousUnion(bridge, inner, PrimType.Bool);

        var symbol = TypeBridge.ToSymbol(outer);

        Assert.Equal("bool | (i32 | string)", symbol.Display);
        Assert.Equal(TypeSymbolKind.Disjunction, symbol.Kind);
        Assert.Equal(new[] { "bool", "i32 | string" }, symbol.Members.Select(member => member.Display));
        Assert.Equal(TypeSymbolKind.Disjunction, symbol.Members[1].Kind);
        Assert.True(TypeBridge.TryGetType(new TypeSymbol("(i32 | string) | bool"), bridge.Module, out var fromWritten));
        Assert.Same(outer, fromWritten);
    }

    [Fact]
    public void ResolvesDisjunctionSymbolsAndWrittenNamesToTheGeneratedUnion()
    {
        using var bridge = new BridgeModule();
        var union = CreateAnonymousUnion(bridge, PrimType.Int32, PrimType.String);

        Assert.True(TypeBridge.TryGetType(TypeBridge.ToSymbol(union), bridge.Module, out var fromSymbol));
        Assert.Same(union, fromSymbol);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("string | i32"), bridge.Module, out var fromWritten));
        Assert.Same(union, fromWritten);

        Assert.True(TypeBridge.TryGetType(new TypeSymbol("i32 | i32 | string"), bridge.Module, out var fromRepeated));
        Assert.Same(union, fromRepeated);
    }

    [Fact]
    public void RejectsDisjunctionsWithUnknownMembersOrNoGeneratedUnion()
    {
        using var bridge = new BridgeModule();
        CreateAnonymousUnion(bridge, PrimType.Int32, PrimType.String);

        Assert.False(TypeBridge.TryGetType(new TypeSymbol("i32 | Missing"), bridge.Module, out _));
        Assert.False(TypeBridge.TryGetType(new TypeSymbol("i32 | i64"), bridge.Module, out _));
    }

    [Fact]
    public void ConvertsTypesWithUnionAttributeToUnionKind()
    {
        using var bridge = new BridgeModule();
        var shape = bridge.Module.CreateType("Domain", "Shape",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            bridge.Resolver.Import(typeof(ValueType)), []);
        shape.GetCustomAttribs(false).Add(new CustomAttrib(
            bridge.Resolver.Import(typeof(System.Runtime.CompilerServices.UnionAttribute)).FindMethod(".ctor")));

        var symbol = TypeBridge.ToSymbol(shape);

        Assert.Equal("Shape", symbol.Display);
        Assert.Equal(TypeSymbolKind.Union, symbol.Kind);
    }
}
