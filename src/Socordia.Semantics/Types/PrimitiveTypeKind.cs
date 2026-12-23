namespace Socordia.Semantics.Types;

/// <summary>
/// Identifies a Socordia primitive type independently of its CLR representation.
/// </summary>
public enum PrimitiveTypeKind
{
    /// <summary>The general object type.</summary>
    Object,

    /// <summary>The void type.</summary>
    None,

    /// <summary>The boolean type.</summary>
    Bool,

    /// <summary>The unsigned 8-bit integer type.</summary>
    U8,

    /// <summary>The unsigned 16-bit integer type.</summary>
    U16,

    /// <summary>The unsigned 32-bit integer type.</summary>
    U32,

    /// <summary>The unsigned 64-bit integer type.</summary>
    U64,

    /// <summary>The signed 8-bit integer type.</summary>
    I8,

    /// <summary>The signed 16-bit integer type.</summary>
    I16,

    /// <summary>The signed 32-bit integer type.</summary>
    I32,

    /// <summary>The signed 64-bit integer type.</summary>
    I64,

    /// <summary>The 16-bit floating-point type.</summary>
    F16,

    /// <summary>The 32-bit floating-point type.</summary>
    F32,

    /// <summary>The 64-bit floating-point type.</summary>
    F64,

    /// <summary>The character type.</summary>
    Char,

    /// <summary>The string type.</summary>
    String,

    /// <summary>The decimal type.</summary>
    Decimal
}
