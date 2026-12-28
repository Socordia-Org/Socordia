using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Compilation;
using Socordia.Semantics.Binding;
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
        if (node.IsMemoryUnion)
        {
            EmitMemoryUnion(context, node);
            return;
        }

        var module = context.Compilation.Module;
        var objectType = module.Resolver.SysTypes.Object;

        // A generic union declares its type parameters as a generic class or struct does, so its case types can name them.
        var genericParameters = Utils.CreateGenericParameters(node.TypeParameters, node.GenericConstraints);
        var typeName = TypeNameSyntax.DefinitionName(node.Name, genericParameters.Length);
        var type = module.CreateType(context.GetNamespaceOf(node), typeName,
            GetModifiers(node) | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            context.KnownTypes.ValueType, genericParameters.Length == 0 ? null! : genericParameters);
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
            var caseTypeDesc = Utils.GetTypeFromNode(caseType, type, caseType,
                genericParameters.Length == 0 ? null : genericParameters);
            if (caseTypeDesc is null)
            {
                caseType.AddError($"Type '{caseType}' not found");
                continue;
            }

            var parameter = new ParamDef(new TypeSig(caseTypeDesc), "value");
            var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void),
                [This(type), parameter],
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);

            Generate(ctor, builder =>
            {
                var argument = ctor.Body.Args[1];
                // A type parameter may be instantiated with a value type, so it is boxed too; boxing a reference is a no-op.
                Value stored = caseTypeDesc.IsValueType || caseTypeDesc is GenericParamType
                    ? builder.CreateBox(caseTypeDesc, argument)
                    : argument;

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

        Utils.EmitAttributesLater(context, node, type);
    }

    // `Args` holds the declared parameters, so a method that reads its own fields takes `this` like a constructor.
    // A generic union refers to itself with its own type parameters, as a generic struct's members do; an open
    // definition is not a valid type for `this`.
    private static ParamDef This(TypeDef type) => new(new TypeSig(type.SelfType().CreateByref()), "this");

    // `union Color { let value: u32 = 0; let mut R: u8 = 0; }`: a struct with explicit layout whose fields all sit at
    // the offsets written after `=` (offset 0 when none is written). The fields therefore overlap in memory.
    private static void EmitMemoryUnion(Driver context, UnionDeclaration node)
    {
        var module = context.Compilation.Module;
        var type = module.CreateType(context.GetNamespaceOf(node), node.Name,
            GetModifiers(node) | TypeAttributes.Sealed | TypeAttributes.ExplicitLayout);
        type.SetBaseType(context.KnownTypes.ValueType);

        var instanceFields = 0;

        foreach (var member in node.Members)
        {
            var fieldType = Utils.GetTypeFromNode(member.Type, type);
            var isStatic = member.HasModifier(Modifier.Static);
            var offset = isStatic ? -1 : FieldOffset(member);
            var attributes = FieldAttributes.Public | (isStatic ? FieldAttributes.Static : 0);

            type.CreateField(member.Name, new TypeSig(fieldType), attributes, null, offset, null);

            if (!isStatic)
            {
                instanceFields++;
            }
        }

        if (instanceFields > 0)
        {
            CommonIR.GenerateCtor(type);
        }

        CommonIR.GenerateEmptyCtor(type);

        Utils.EmitAttributesLater(context, node, type);
    }

    // The field offset is the initializer of a memory-union field: `let value: u32 = 0;`. A missing initializer means
    // offset 0, so every field of a plain union overlaps.
    private static int FieldOffset(VariableStatement field)
    {
        if (field.Initializer is EmptyNode)
        {
            return 0;
        }

        var value = Utils.GetLiteralValue(field.Initializer);
        long? offset = value switch
        {
            int i => i,
            uint u => u,
            long l => l,
            ulong ul when ul <= int.MaxValue => (long)ul,
            short s => s,
            ushort us => us,
            byte b => b,
            sbyte sb => sb,
            _ => null
        };

        if (offset is null or < 0 or > int.MaxValue)
        {
            field.AddError("The offset of a memory union field must be a non-negative integer literal");
            return 0;
        }

        return (int)offset.Value;
    }

    // A generated method has no source, so its body is written here and its IL generated right away.
    private static void Generate(MethodDef method, Action<IRBuilder> emit)
    {
        method.Body = new MethodBody(method);

        var builder = new IRBuilder(method.Body.CreateBlock());
        emit(builder);

        method.ILBody = ILGenerator.GenerateCode(method.Body);
    }

    private static TypeAttributes GetModifiers(Declaration node)
    {
        var attrs = TypeAttributes.Public;

        foreach (var modifier in node.Modifiers)
        {
            attrs |= modifier switch
            {
                Modifier.Static => TypeAttributes.Sealed | TypeAttributes.Abstract,
                Modifier.Internal => TypeAttributes.NotPublic,
                Modifier.Public => TypeAttributes.Public,
                Modifier.Mutable => 0,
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