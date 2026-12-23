using Cilica.AsmIO;
using Socordia.Semantics.Bridging;
using Socordia.Semantics.Types;

namespace SocordiaC.Compilation;

public static class TypeDeducer
{
    public static bool TryGetPrimType(string name, out PrimType type) => TypeBridge.TryGetPrimType(name, out type);

    public static bool TryGetRuntimePrimitiveTypeName(string name, out string typeName)
    {
        if (PrimitiveTypeNames.TryGetKind(name, out var kind) && kind == PrimitiveTypeKind.Decimal
            && PrimitiveTypeNames.TryGetClrType(name, out var clr) && clr.FullName is { } fullName)
        {
            typeName = fullName;
            return true;
        }

        typeName = "";
        return false;
    }

    public static bool TryGetPrimitiveType(string name, ModuleResolver resolver, out TypeDesc? type)
    {
        if (TryGetPrimType(name, out var primitive))
        {
            type = primitive;
            return true;
        }

        if (TryGetRuntimePrimitiveTypeName(name, out var runtimeName))
        {
            type = resolver.FindType(runtimeName);
            return true;
        }

        type = null;
        return false;
    }
}