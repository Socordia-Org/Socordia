using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Compilation;

// A `let` variable that a lambda reads lives in a box: a generated class with one field that holds the value. The
// function and every lambda that captures the variable keep the same box, so they see one variable, as in C#.
public static class CapturedBoxes
{
    // Declares a variable of the given type and stores the value in it. A name a lambda reads lives in a box, so the lambda
    // and this function share it; any other name is a plain local.
    public static VariableScopeItem Declare(BodyCompilation compilation, string name, TypeDesc type, Value value,
        bool isMutable, IReadOnlyList<TagDefinition>? tags = null, List<string?>? elementNames = null)
    {
        if (!compilation.CapturedNames.Contains(name))
        {
            var slot = compilation.Method.Body!.CreateVar(type, name);
            compilation.Builder.CreateStore(slot, value);
            return new VariableScopeItem { Slot = slot, Name = name, IsMutable = isMutable, Tags = tags ?? [], ElementNames = elementNames };
        }

        var (box, valueField) = Create(compilation, type, name);
        var boxSlot = compilation.Method.Body!.CreateVar(box, name);
        compilation.Builder.CreateStore(boxSlot, compilation.Builder.CreateNewObj(box.FindMethod(".ctor")!, []));
        compilation.Builder.CreateFieldStore(valueField, compilation.Builder.CreateLoad(boxSlot), value);
        return new VariableScopeItem
        {
            Slot = boxSlot, Name = name, IsMutable = isMutable, BoxField = valueField, Tags = tags ?? [],
            ElementNames = elementNames
        };
    }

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
