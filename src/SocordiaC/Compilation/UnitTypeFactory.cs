using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Compilation;
using Socordia.Core.CompilerService;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation;

// Creates the type a unit stands for: a `Measure` type around the raw value, with a constructor, a `Name` and a
// `ToString`. A declared unit and a unit the compiler synthesized from a prefixed name look the same, so a consumer
// cannot tell them apart.
public static class UnitTypeFactory
{
    // The unit name is the text a value prints, the type name is what the assembly exposes. They differ for a prefixed
    // unit: `kW` prints as `kW` and is the type `KiloWatt`.
    public static TypeDef Create(Driver context, string ns, string typeName, string unitName, TypeName rawType)
    {
        var module = context.Compilation.Module;
        var type = module.CreateType(ns, typeName, TypeAttributes.Public, module.Resolver.Import(typeof(object)));

        type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<MeasureAttribute>());

        var nameField = type.CreateField("Name", new TypeSig(PrimType.String),
            FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault,
            unitName);

        // The spelling of the unit is its parse symbol, even when the generated type has a different name.
        var symbol = type.CreateField("ParseSymbol", new TypeSig(PrimType.String), nameField.Attribs, unitName);
        symbol.AddCompilerGeneratedAttribute(context.Compilation);
        context.UnitParseSymbols.Add(symbol);

        var valueType = Utils.GetTypeFromNode(rawType, type);
        var valueField = type.CreateField("value__", new TypeSig(valueType));

        var ctor = CreateCtor(type, valueType);
        var toString = CreateToString(type, nameField, valueField);

        ctor.AddCompilerGeneratedAttribute(context.Compilation);
        toString.AddCompilerGeneratedAttribute(context.Compilation);
        nameField.AddCompilerGeneratedAttribute(context.Compilation);
        valueField.AddCompilerGeneratedAttribute(context.Compilation);

        return type;
    }

    private static MethodDef CreateToString(TypeDef type, FieldDef nameField, FieldDef valueField)
    {
        var toString = type.CreateMethod("ToString", new TypeSig(PrimType.String),
            [new ParamDef(new TypeSig(type), "this")], MethodAttributes.Public | MethodAttributes.Virtual);
        toString.Body = new MethodBody(toString);

        var ir = new IRBuilder(toString.Body.CreateBlock());

        // Load the value field
        var fld = ir.CreateFieldAddr(valueField, toString.Body.Args[0]);

        // Call ToString on the value field
        var valueType = type.Module.Resolver.SysTypes.GetPrimitiveDef(valueField.Type.Kind);
        var valueString = ir.Emit(new CallInst(valueType.FindMethod("ToString"), [fld]));

        var name = ConstString.Create(" " + (string)nameField.DefaultValue);

        var concat = type.Module.Resolver.SysTypes.String.FindMethod("Concat",
            new MethodSig(PrimType.String, [PrimType.String, PrimType.String]));
        var result = ir.Emit(new CallInst(concat, [valueString, name]));

        ir.Emit(new ReturnInst(result));

        toString.ILBody = ILGenerator.GenerateCode(toString.Body);

        return toString;
    }

    private static MethodDef CreateCtor(TypeDef type, TypeDesc valueType)
    {
        var valueField = type.Fields.Single(field => field.Name == "value__");

        var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void),
            [new ParamDef(new TypeSig(type), "this"), new ParamDef(new TypeSig(valueType), "value")],
            MethodAttributes.SpecialName | MethodAttributes.RTSpecialName | MethodAttributes.Public);
        ctor.Body = new MethodBody(ctor);

        var ir = new IRBuilder(ctor.Body.CreateBlock());

        var objCtor = type.Module.Resolver.SysTypes.Object.FindMethod(".ctor");
        ir.CreateCall(objCtor, ctor.Body.Args[0]);

        ir.CreateFieldStore(valueField, ctor.Body.Args[0], ctor.Body.Args[1]);

        ir.Emit(new ReturnInst());

        ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);

        return ctor;
    }
}
