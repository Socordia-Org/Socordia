using Cilica.AsmIO;
using Socordia.Semantics.Library;
using Socordia.Semantics.Types;
using SocordiaC.Compilation;
using Xunit;

namespace CompilerCompatibility.Tests;

public class PrimitiveTypeNamesTests
{
    [Theory]
    [InlineData("obj", PrimitiveTypeKind.Object)]
    [InlineData("none", PrimitiveTypeKind.None)]
    [InlineData("bool", PrimitiveTypeKind.Bool)]
    [InlineData("u8", PrimitiveTypeKind.U8)]
    [InlineData("u16", PrimitiveTypeKind.U16)]
    [InlineData("u32", PrimitiveTypeKind.U32)]
    [InlineData("u64", PrimitiveTypeKind.U64)]
    [InlineData("i8", PrimitiveTypeKind.I8)]
    [InlineData("i16", PrimitiveTypeKind.I16)]
    [InlineData("i32", PrimitiveTypeKind.I32)]
    [InlineData("i64", PrimitiveTypeKind.I64)]
    [InlineData("f16", PrimitiveTypeKind.F16)]
    [InlineData("f32", PrimitiveTypeKind.F32)]
    [InlineData("f64", PrimitiveTypeKind.F64)]
    [InlineData("char", PrimitiveTypeKind.Char)]
    [InlineData("string", PrimitiveTypeKind.String)]
    [InlineData("decimal", PrimitiveTypeKind.Decimal)]
    public void ClassifiesEveryPrimitiveTypeName(string name, PrimitiveTypeKind expected)
    {
        Assert.True(PrimitiveTypeNames.IsPrimitive(name));
        Assert.True(PrimitiveTypeNames.TryGetKind(name, out var kind));
        Assert.Equal(expected, kind);
    }

    [Theory]
    [InlineData("I32")]
    [InlineData("Decimal")]
    [InlineData("unknown")]
    [InlineData("")]
    public void IsCaseSensitiveAndRejectsUnknownNames(string name)
    {
        Assert.False(PrimitiveTypeNames.IsPrimitive(name));
        Assert.False(PrimitiveTypeNames.TryGetKind(name, out _));
    }

    [Theory]
    [InlineData("obj", typeof(object), "Object")]
    [InlineData("none", typeof(void), "Void")]
    [InlineData("bool", typeof(bool), "Boolean")]
    [InlineData("u8", typeof(byte), "Byte")]
    [InlineData("i8", typeof(sbyte), "SByte")]
    [InlineData("i16", typeof(short), "Int16")]
    [InlineData("u16", typeof(ushort), "UInt16")]
    [InlineData("i32", typeof(int), "Int32")]
    [InlineData("u32", typeof(uint), "UInt32")]
    [InlineData("i64", typeof(long), "Int64")]
    [InlineData("u64", typeof(ulong), "UInt64")]
    [InlineData("f16", typeof(Half), "Half")]
    [InlineData("f32", typeof(float), "Single")]
    [InlineData("f64", typeof(double), "Double")]
    [InlineData("char", typeof(char), "Char")]
    [InlineData("string", typeof(string), "String")]
    [InlineData("decimal", typeof(decimal), "Decimal")]
    public void MapsPrimitiveNamesAndClrTypesBothWays(string name, Type clrType, string clrName)
    {
        Assert.True(PrimitiveTypeNames.TryGetClrType(name, out var resolved));
        Assert.Equal(clrType, resolved);
        Assert.Equal(clrName, PrimitiveTypeNames.ClrTypeName(name));

        Assert.True(PrimitiveTypeNames.TryGetClrTypeByClrName(clrName, out var byShortName));
        Assert.Equal(clrType, byShortName);
        Assert.True(PrimitiveTypeNames.TryGetClrTypeByClrName(clrType.FullName!, out var byFullName));
        Assert.Equal(clrType, byFullName);

        Assert.True(PrimitiveTypeNames.TryGetName(clrType, out var roundTrip));
        Assert.Equal(name, roundTrip);
        Assert.True(PrimitiveTypeNames.IsPrimitiveClrType(clrType));
        Assert.Equal(clrName, LibraryIndex.ClrTypeName(name));
    }

    [Fact]
    public void KeepsUnknownClrNamesAndMapsPrimitiveValues()
    {
        Assert.False(PrimitiveTypeNames.TryGetClrType("Custom", out _));
        Assert.False(PrimitiveTypeNames.TryGetClrTypeByClrName("Custom", out _));
        Assert.False(PrimitiveTypeNames.TryGetClrTypeByClrName("System.Custom", out _));
        Assert.False(PrimitiveTypeNames.TryGetClrTypeByClrName("IntPtr", out _));
        Assert.Equal("Custom", PrimitiveTypeNames.ClrTypeName("Custom"));
        Assert.False(PrimitiveTypeNames.IsPrimitiveClrType(typeof(CustomType)));

        Assert.Equal("i32", PrimitiveTypeNames.NameOfValue(1));
        Assert.Equal("decimal", PrimitiveTypeNames.NameOfValue(1.5m));
        Assert.Equal("f16", PrimitiveTypeNames.NameOfValue((Half)1));
        Assert.Null(PrimitiveTypeNames.NameOfValue(null));
        Assert.Null(PrimitiveTypeNames.NameOfValue(new CustomType()));

        Assert.Equal("decimal", LibraryIndex.ToSocordiaTypeName(typeof(decimal)));
        Assert.Equal("obj", LibraryIndex.ToSocordiaTypeName(typeof(object)));
        Assert.Equal("f16", LibraryIndex.ToSocordiaTypeName(typeof(Half)));
        Assert.Null(LibraryIndex.ToSocordiaTypeName(typeof(void)));
    }

    [Theory]
    [InlineData("i32", "System")]
    [InlineData("string", "System")]
    [InlineData("List`1", "System.Collections.Generic")]
    [InlineData("List", "System.Collections.Generic")]
    public void LibraryLookup_NormalizesPrimitiveAndArityNames(string typeName, string expectedNamespace)
    {
        Assert.Contains(expectedNamespace, LibraryIndex.NamespacesDeclaring(typeName, []));
        Assert.True(LibraryIndex.DeclaresType(typeName, []));
        Assert.NotEmpty(LibraryIndex.LibraryTypesNamed(typeName, []));
        Assert.NotNull(LibraryIndex.LibraryTypeNamed(typeName, []));
    }

    [Fact]
    public void LibraryLookup_UnknownTypeNameHasNoNamespace()
    {
        Assert.Empty(LibraryIndex.NamespacesDeclaring("NoSuchLibraryType", []));
        Assert.False(LibraryIndex.DeclaresType("NoSuchLibraryType", []));
    }

    [Theory]
    [InlineData("List`1", "Add")]
    [InlineData("List", "Add")]
    [InlineData("string", "ToUpper")]
    public void LibraryMethodLookup_NormalizesTypeName(string typeName, string methodName)
    {
        Assert.NotEmpty(LibraryIndex.MethodsOf(typeName, methodName, isStatic: false));
    }

    private sealed class CustomType;

    [Fact]
    public void CompilerAdapterMapsPrimTypesAndRuntimePrimitivesSeparately()
    {
        Assert.True(TypeDeducer.TryGetPrimType("i32", out var int32));
        Assert.Equal(PrimType.Int32, int32);
        Assert.False(TypeDeducer.TryGetPrimType("decimal", out _));
        Assert.False(TypeDeducer.TryGetPrimType("f16", out _));

        Assert.True(TypeDeducer.TryGetRuntimePrimitiveTypeName("decimal", out var decimalType));
        Assert.Equal("System.Decimal", decimalType);
        Assert.False(TypeDeducer.TryGetRuntimePrimitiveTypeName("f16", out _));
    }
}
