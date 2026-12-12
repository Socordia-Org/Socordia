using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Compilation;
using Socordia.Core.CompilerService;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Listeners;

public class CollectUnitsListener : Listener<Driver, AstNode, UnitDeclaration>
{
    private FieldDef nameField;
    private FieldDef valueField;

    protected override void ListenToNode(Driver context, UnitDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var type = context.Compilation.Module.CreateType(ns, ParsingUtils.ToPascalCase(node.Name),
            TypeAttributes.Public, context.Compilation.Module.Resolver.Import(typeof(object)));

        type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<MeasureAttribute>());

        nameField = type.CreateField("Name", new TypeSig(PrimType.String),
            FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault,
            node.Name);

        var valueType = Utils.GetTypeFromNode(node.Type, type);
        valueField = type.CreateField("value__", new TypeSig(valueType));

        var ctor = CreateCtor(type, valueType);
        var toString = CreateToString(type);

        ctor.AddCompilerGeneratedAttribute(context.Compilation);
        toString.AddCompilerGeneratedAttribute(context.Compilation);
        nameField.AddCompilerGeneratedAttribute(context.Compilation);
        valueField.AddCompilerGeneratedAttribute(context.Compilation);

        Utils.EmitAnnotations(node, type);
    }

    private MethodDef CreateToString(TypeDef type)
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

    private MethodDef CreateCtor(TypeDef type, TypeDesc valueType)
    {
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
