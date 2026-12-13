using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation;

public class CommonIR
{

    // The fields the generated constructor takes: the ones the type declares, without the fields the compiler created
    // for an auto property (`<Name>k__BackingField`).
    private static IEnumerable<FieldDef> FieldsForCtor(TypeDef type) =>
        type.Fields.Where(field => !IsGeneratedBackingField(field.Name));

    public static bool IsGeneratedBackingField(string name) =>
        name.StartsWith('<') && name.EndsWith(">k__BackingField", StringComparison.Ordinal);

    public static MethodDef GenerateCtor(TypeDef type)
    {
        // Structs are initialized through a managed pointer to `this`, classes through the reference.
        var thisType = type.IsValueType ? new TypeSig(type.CreateByref()) : new TypeSig(type);
        var parameters = new List<ParamDef> { new(thisType, "this") };

        // A field the compiler created for an auto property is not part of the constructor: the property is how its
        // value is reached, so it must not show up in `Type::new(...)`.
        foreach (var field in FieldsForCtor(type))
        {
            parameters.Add(new ParamDef(new TypeSig(field.Type), field.Name));
        }

        var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void), [.. parameters],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        ctor.Body = new MethodBody(ctor);

        var irBuilder = new IRBuilder(ctor.Body.CreateBlock());

        foreach (var arg in ctor.Body.Args.Skip(1))
        {
            irBuilder.CreateFieldStore(type.FindField(arg.Name), ctor.Body.Args[0], arg);
        }

        irBuilder.Emit(new ReturnInst());

        ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);

        return ctor;
    }

    public static void GenerateEmptyCtor(TypeDef type)
    {
        // Structs are initialized through a managed pointer to `this`, classes through the reference.
        var thisType = type.IsValueType ? new TypeSig(type.CreateByref()) : new TypeSig(type);
        var parameters = new List<ParamDef> { new(thisType, "this") };

        var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void), [.. parameters],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        ctor.Body = new MethodBody(ctor);
        var irBuilder = new IRBuilder(ctor.Body.CreateBlock());

        irBuilder.Emit(new ReturnInst());

        ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);
    }
}