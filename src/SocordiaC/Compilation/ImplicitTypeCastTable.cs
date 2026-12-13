using Cilica.AsmIO;

namespace SocordiaC.Compilation;

// Decides whether a value of one type can be stored where another type is expected: an argument of a call, a field, a
// local variable. The rule is the one the IR accepts, which is not the stack compatibility of the runtime: `true` does
// not fit an `i32` even though both are an integer on the stack, and a number is not widened implicitly either. What
// does fit is a reference of a derived type where the base is expected.
public static class ImplicitTypeCastTable
{
    // `from` is the type of the value, `target` the one the place expects. Both are `TypeDesc`, because a primitive is
    // not a `TypeDef`.
    public static bool CanAssignTo(TypeDesc from, TypeDesc target)
    {
        if (from == target)
        {
            return true;
        }

        // A derived type fits the base it derives from: `MemoryStream` into a `Stream` parameter. A conversion the IR
        // does not emit — a box into `obj`, a widening number, a call to an `implicit` operator — is not accepted here,
        // because the call would fail verification afterwards and hide the real error. A value type reaches `object`
        // only through a box, so it takes that path as well.
        return from is TypeDef { IsValueType: false } declared && declared.Inherits(target);
    }
}