using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Listeners;

// `nominal type CustomerId = i64;` is a distinct value type with one read-only field, `Value`, of the base type. Because the
// CLR type is its own, two nominal types over the same base are different types to every caller.
public class CollectNominalTypeListener : Listener<Driver, AstNode, NominalTypeDeclaration>
{
    protected override void ListenToNode(Driver context, NominalTypeDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var baseValue = context.Compilation.Module.Resolver.Import(typeof(ValueType));
        var type = context.Compilation.Module.CreateType(ns, node.Name,
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout, baseValue);

        // The base type is resolved against the new type, as an enum's base type is. Only numbers, decimal, Half and
        // Guid can be nominal; anything else (a string, a class, a struct) is reported at the base type and gets no
        // `Value` field.
        var valueType = Utils.GetTypeFromNode(node.BaseType, type);
        if (!IsAllowedBase(valueType))
        {
            node.BaseType.AddError($"A nominal type can only wrap a number, decimal, Half or Guid, not '{valueType}'");
            return;
        }

        // The field is read-only: it is set by the constructor and never written afterwards.
        var field = type.CreateField("Value", new TypeSig(valueType), FieldAttributes.Public | FieldAttributes.InitOnly);

        // `CustomerId::new(42)` gives the value its nominal type: the constructor stores the base value in `Value`.
        var parameter = new ParamDef(new TypeSig(valueType), "value");
        var constructor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void),
            [new ParamDef(new TypeSig(type.SelfType().CreateByref()), "this"), parameter],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);

        // The IL body is generated from the IR, as for every method the compiler emits. Without it the constructor has no
        // code and the assembly does not load.
        constructor.Body = new MethodBody(constructor);
        var builder = new IRBuilder(constructor.Body.CreateBlock());
        builder.CreateFieldStore(field, constructor.Body.Args[0], constructor.Body.Args[1]);
        builder.CreateReturn();
        constructor.ILBody = ILGenerator.GenerateCode(constructor.Body);
    }

    // Integers and floating-point numbers, decimal, Half and Guid. Half and Guid are checked by name, because they are
    // runtime types rather than primitives of the compiler.
    private static bool IsAllowedBase(TypeDesc type)
    {
        if (type is PrimType primitive)
        {
            return primitive.IsInt() || primitive == PrimType.Single || primitive == PrimType.Double;
        }

        return TagRules.IsDecimal(type)
               || (type is TypeDefOrSpec { Namespace: "System", Name: "Half" or "Guid" });
    }

    protected override bool ShouldListenToChildren(Driver context, NominalTypeDeclaration node)
    {
        return false;
    }
}
