using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using SocordiaC.Compilation.Listeners.Body;
using System.Reflection;

namespace SocordiaC.Compilation;

// A `let` variable that a lambda reads lives in a box: a generated class with one field that holds the value. The
// function and every lambda that captures the variable keep the same box, so they see one variable, as in C#.
public static class CapturedBoxes
{
    // Creates a box type in the module of the globals and returns it with its value field.
    public static (TypeDef Box, FieldDef Value) Create(BodyCompilation compilation, TypeDesc valueType, string name)
    {
        var globals = compilation.Method.Definition.DeclaringType;
        var box = globals.Module.CreateType(globals.Namespace, $"<box>{name}{Utils.GenerateIdentifier()}",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
            globals.Module.Resolver.SysTypes.Object);
        var value = box.CreateField("Value", new TypeSig(valueType), FieldAttributes.Public);

        var constructor = box.CreateMethod(".ctor", new TypeSig(PrimType.Void),
            [new ParamDef(new TypeSig(box), "this")],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        constructor.Body = new Cilica.IR.MethodBody(constructor);
        var builder = new IRBuilder(constructor.Body.CreateBlock());
        builder.CreateCall(compilation.Driver.Compilation.Module.Resolver.SysTypes.Object.FindMethod(".ctor")!,
            constructor.Body.Args[0]);
        builder.CreateReturn();
        constructor.ILBody = ILGenerator.GenerateCode(constructor.Body);

        return (box, value);
    }
}
