using Cilica.AsmIO;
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
