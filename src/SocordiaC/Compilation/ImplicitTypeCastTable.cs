using Cilica.AsmIO;
using Socordia.Semantics.Binding;

namespace SocordiaC.Compilation;

// Compatibility adapter for compiler call sites; the shared rules live in Socordia.Semantics.
public static class ImplicitTypeCastTable
{
    public static bool CanAssignTo(TypeDesc from, TypeDesc target) => ConversionRules.CanAssignTo(from, target);

    public static bool IsArraySequence(TypeDef definition) => ConversionRules.IsArraySequence(definition);

    public static bool Implements(TypeDesc type, TypeDesc target) => ConversionRules.Implements(type, target);

    public static bool IsWidening(TypeDesc from, TypeDesc target) => ConversionRules.IsWidening(from, target);

    public static bool CanEmitWidening(PrimType from, PrimType target) => ConversionRules.CanEmitWidening(from, target);

    public static bool IsReference(TypeDesc type) => ConversionRules.IsReference(type);

    public static bool IsBoxing(TypeDesc from, TypeDesc target) => ConversionRules.IsBoxing(from, target);

    public static PrimType? CommonNumericType(PrimType left, PrimType right) => ConversionRules.CommonNumericType(left, right);

    public static bool IsNumeric(PrimType type) => ConversionRules.IsNumeric(type);

    public static bool IsUnsigned(PrimType type) => ConversionRules.IsUnsigned(type);
}
