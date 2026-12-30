using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;

namespace SocordiaC.Compilation;

// The calls of the factory methods and the small run-time values they take.
public sealed partial class ExpressionTreeLowering
{
    private const string FactoryType = "System.Linq.Expressions.Expression";

    // The factory method with the given name whose parameter types read as `signature`.
    private Value Factory(string name, string signature, params Value[] arguments)
    {
        var method = Utils.StaticMethods(resolver.FindType(FactoryType))
            .First(candidate => candidate.Name == name && Utils.MethodTypeParameters(candidate).Count == 0
                && Signature(candidate) == signature);
        return builder.CreateCall(method, arguments);
    }

    private static string Signature(MethodDesc method) =>
        string.Join(",", method.ParamSig.Select(parameter => Describe(parameter.Type)));

    private static string Describe(TypeDesc type)
    {
        if (type is ArrayType array)
        {
            return Describe(array.ElemType) + "[]";
        }

        var name = type.Name;
        var arity = name.IndexOf('`');
        return arity < 0 ? name : name[..arity];
    }

    private TypeDesc Import(Type type) => resolver.Import(type);

    private Value TypeOfValue(TypeDesc type)
    {
        var handle = builder.Emit(new CilIntrinsic.LoadHandle(resolver, type));
        var fromHandle = Import(typeof(Type)).FindMethod("GetTypeFromHandle")!;
        return builder.Emit(new CallInst(fromHandle, [handle]));
    }

    private Value NewArray(TypeDesc elementType, IReadOnlyList<Value> values)
    {
        var array = builder.CreateNewArray(elementType, ConstInt.CreateI(values.Count));
        for (var index = 0; index < values.Count; index++)
        {
            builder.CreateArrayStore(array, ConstInt.CreateI(index), values[index], elementType, false);
        }

        return array;
    }

    private Value ExpressionArray(IReadOnlyList<Value> values) =>
        NewArray(Import(typeof(System.Linq.Expressions.Expression)), values);

    // Keeps a tree node in a local, so every use reads the same node.
    private Value Keep(Value value, Type type)
    {
        var slot = compilation.Method.Body!.CreateVar(Import(type), Utils.GenerateIdentifier());
        builder.CreateStore(slot, value);
        return builder.CreateLoad(slot);
    }

    // Declares a parameter or local of the tree.
    private TreeNode Declare(string name, TypeDesc type)
    {
        var parameter = Keep(Factory("Parameter", "Type,String", TypeOfValue(type), ConstString.Create(name)),
            typeof(System.Linq.Expressions.ParameterExpression));
        return names[name] = new TreeNode(parameter, type);
    }

    private static TreeNode Void(Value tree) => new(tree, PrimType.Void);

    // A value that is known when the tree is built, held by the tree as a constant.
    private TreeNode Snapshot(Value value)
    {
        var type = value.ResultType!;
        var boxed = type.IsValueType ? builder.CreateBox(type, value) : value;
        return new TreeNode(Factory("Constant", "Object,Type", boxed, TypeOfValue(type)), type);
    }

    private static bool SameType(TypeDesc left, TypeDesc right) =>
        ReferenceEquals(left, right) || left.ToString() == right.ToString();

    private TreeNode Convert(TreeNode node, TypeDesc type) =>
        new(Factory("Convert", "Expression,Type", node.Tree, TypeOfValue(type)), type);

    // Adds the conversion the compiler applies implicitly, which the factory methods do not apply themselves.
    private TreeNode? Coerce(TreeNode node, TypeDesc type, AstNode at)
    {
        if (SameType(node.Type, type))
        {
            return node;
        }

        if (!ImplicitTypeCastTable.CanAssignTo(node.Type, type))
        {
            at.AddError($"Type mismatch in expression tree: expected '{type.Name}' but the value is '{node.Type.Name}'");
            return null;
        }

        return Convert(node, type);
    }
}
