using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Listeners;

// `union Content(string, object);` is a type union in the shape C# lowers a union declaration to: a struct that holds
// its content as one object reference, with a constructor per case type and a `Value` getter. It declares no cases of
// its own, so the types it names stay the types they are.
public class CollectUnionsListener : Listener<Driver, AstNode, UnionDeclaration>
{
    protected override void ListenToNode(Driver context, UnionDeclaration node)
    {
        var module = context.Compilation.Module;
        var objectType = module.Resolver.SysTypes.Object;

        var type = module.CreateType(context.GetNamespaceOf(node), node.Name,
            GetModifiers(node) | TypeAttributes.Sealed | TypeAttributes.SequentialLayout);
        type.SetBaseType(context.KnownTypes.ValueType);
        type.AddCompilerGeneratedAttribute(context.Compilation);
        type.AddUnionAttribute(context.Compilation);

        var value = type.CreateField("<Value>k__BackingField", new TypeSig(objectType), FieldAttributes.Private);

        // `public object? Value { get; }`. Socordia has no property metadata yet, so the property is emitted as its
        // getter - the shape an auto property has in this compiler.
        var getter = type.CreateMethod("get_Value", new TypeSig(objectType), [This(type)],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig);
        Generate(getter, builder => builder.CreateReturn(builder.CreateFieldLoad(value, getter.Body.Args[0])));

        // One constructor per case type: `public Content(string value) => Value = value;`. A value type is boxed, so
        // the union stores every case in the same field.
        foreach (var caseType in node.CaseTypes)
        {
            var caseTypeDesc = Utils.GetTypeFromNode(caseType, type);
            if (caseTypeDesc is null)
            {
                caseType.AddError($"Type '{caseType}' not found");
                continue;
            }

            var parameter = new ParamDef(new TypeSig(caseTypeDesc), "value");
            var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void),
                [new ParamDef(new TypeSig(type.CreateByref()), "this"), parameter],
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);

            Generate(ctor, builder =>
            {
                var argument = ctor.Body.Args[1];
                Value stored = caseTypeDesc.IsValueType ? builder.CreateBox(caseTypeDesc, argument) : argument;

                builder.CreateFieldStore(value, ctor.Body.Args[0], stored);
                builder.CreateReturn();
            });
        }

        // The content decides the text and the hash code, so both go to the value the union holds.
        var toString = type.CreateMethod("ToString", new TypeSig(PrimType.String), [This(type)],
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual);
        Generate(toString, builder => builder.CreateReturn(builder.CreateCallVirt(
            objectType.FindMethod("ToString"), [builder.CreateFieldLoad(value, toString.Body.Args[0])])));

        var getHashCode = type.CreateMethod("GetHashCode", new TypeSig(PrimType.Int32), [This(type)],
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual);
        Generate(getHashCode, builder => builder.CreateReturn(builder.CreateCallVirt(
            objectType.FindMethod("GetHashCode"), [builder.CreateFieldLoad(value, getHashCode.Body.Args[0])])));

        Utils.EmitAnnotations(node, type);
    }

    // `Args` holds the declared parameters, so a method that reads its own fields takes `this` like a constructor.\n    private static ParamDef This(TypeDef type) => new(new TypeSig(type.CreateByref()), "this");\n\n    // `Args` holds the declared parameters, so a method that reads its own fields declares `this` like a constructor.
    private static ParamDef This(TypeDef type) => new(new TypeSig(type.CreateByref()), "this");

    // A generated method has no source, so its body is written here and its IL generated right away.
    private static void Generate(MethodDef method, Action<IRBuilder> emit)
    {
        method.Body = new MethodBody(method);

        var builder = new IRBuilder(method.Body.CreateBlock());
        emit(builder);

        method.ILBody = ILGenerator.GenerateCode(method.Body);
    }

    private TypeAttributes GetModifiers(Declaration node)
    {
        var attrs = TypeAttributes.Public;

        foreach (var modifier in node.Modifiers)
        {
            attrs |= modifier switch
            {
                Modifier.Static => TypeAttributes.Sealed | TypeAttributes.Abstract,
                Modifier.Internal => TypeAttributes.NotPublic,
                Modifier.Public => TypeAttributes.Public,
                _ => throw new NotImplementedException()
            };
        }

        if (node.Modifiers.Contains(Modifier.Private) || node.Modifiers.Contains(Modifier.Internal))
        {
            attrs &= ~TypeAttributes.Public;
        }

        return attrs;
    }
}