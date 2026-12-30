using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Types;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation;

// The tree form of expressions.
public sealed partial class ExpressionTreeLowering
{
    private static readonly Dictionary<string, (string Factory, string Operator)> Arithmetic = new()
    {
        ["+"] = ("Add", "op_Addition"),
        ["-"] = ("Subtract", "op_Subtraction"),
        ["*"] = ("Multiply", "op_Multiply"),
        ["/"] = ("Divide", "op_Division"),
        ["%"] = ("Modulo", "op_Modulus"),
        ["&"] = ("And", "op_BitwiseAnd"),
        ["|"] = ("Or", "op_BitwiseOr"),
        ["^"] = ("ExclusiveOr", "op_ExclusiveOr"),
        ["**"] = ("Power", ""),
    };

    private static readonly Dictionary<string, string> Comparisons = new()
    {
        ["=="] = "Equal",
        ["!="] = "NotEqual",
        ["<"] = "LessThan",
        ["<="] = "LessThanOrEqual",
        [">"] = "GreaterThan",
        [">="] = "GreaterThanOrEqual",
    };

    private TreeNode? Build(AstNode node, TypeDesc? expected = null)
    {
        switch (node)
        {
            case Identifier id:
                return BuildName(id);

            case NoneLiteral when expected is not null:
                return new TreeNode(Factory("Constant", "Object,Type", ConstNull.Create(), TypeOfValue(expected)),
                    expected);

            case LiteralNode { Value: not null } literal when Utils.TryCreateLiteral(literal.Value, out var constant):
                return Snapshot(constant!);

            case DefaultLiteral when expected is not null:
                return new TreeNode(Factory("Default", "Type", TypeOfValue(expected)), expected);

            case SelfExpression or TypeOfExpression:
                return Snapshot(Utils.CreateValue(node, compilation));

            case BinaryOperatorExpression binary:
                return BuildBinary(binary);

            case UnaryOperatorExpression unary:
                return BuildUnary(unary);

            case TernaryExpression ternary:
                return BuildTernary(ternary, expected);

            case CastExpression cast:
                return BuildCast(cast);

            case CallExpression call:
                return BuildCall(call);

            case InvokeExpression invoke:
                return Build(invoke.Callee) is { } callee
                    ? BuildInvoke(callee, invoke.Arguments.ToList(), invoke)
                    : null;

            case IndexExpression index:
                return Build(index.Array) is { } array ? BuildIndex(array, index.Indices.ToList(), index) : null;

            case CollectionExpression collection:
                return BuildCollection(collection, expected);

            case LambdaExpression lambda:
                return BuildNestedLambda(lambda, expected);

            default:
                return Unsupported(node);
        }
    }

    private static TreeNode? Unsupported(AstNode node)
    {
        node.AddError("This expression cannot be used in an expression tree in this version");
        return null;
    }

    private TreeNode? BuildName(Identifier id)
    {
        if (names.TryGetValue(id.Name, out var declared))
        {
            return declared;
        }

        if (compilation.Scope.TryGet<ScopeItem>(id.Name, out var item))
        {
            // A boxed variable is read from its box when the tree runs, so the tree sees its current value.
            if (item is VariableScopeItem { BoxField: { } boxField } captured)
            {
                var box = Snapshot(builder.CreateLoad(captured.Slot));
                return new TreeNode(Factory("Field", "Expression,String", box.Tree, ConstString.Create(boxField.Name)),
                    captured.Type);
            }

            if (item is VariableScopeItem { IsMutable: true })
            {
                id.AddError($"The mutable variable '{id.Name}' cannot be captured by this expression tree");
                return null;
            }

            return Snapshot(Utils.CreateValue(id, compilation));
        }

        return StaticMember(compilation.Method.Definition.DeclaringType, id.Name, id);
    }

    private TreeNode? BuildBinary(BinaryOperatorExpression binary)
    {
        switch (binary.Operator)
        {
            case "::":
                return BuildStaticAccess(binary);
            case ".":
                return BuildAccess(binary);
            case "=":
                return BuildAssign(binary, null);
            case "+=" or "-=" or "*=" or "/=":
                return BuildAssign(binary, binary.Operator[..1]);
        }

        var left = Build(binary.Left);
        if (left is null)
        {
            return null;
        }

        var right = Build(binary.Right, left.Type);
        return right is null ? null : Combine(binary.Operator, left, right, binary);
    }

    private TreeNode? Combine(string op, TreeNode left, TreeNode right, AstNode at)
    {
        if (op is "&&" or "and" or "||" or "or")
        {
            var name = op is "&&" or "and" ? "AndAlso" : "OrElse";
            return new TreeNode(Factory(name, "Expression,Expression", left.Tree, right.Tree), PrimType.Bool);
        }

        if (op == "+" && (SameType(left.Type, PrimType.String) || SameType(right.Type, PrimType.String)))
        {
            var objects = Import(typeof(object));
            return CallByName(PrimType.String, "Concat", [], [Convert(left, objects), Convert(right, objects)],
                PrimType.String);
        }

        (left, right) = Promote(left, right);

        if (Comparisons.TryGetValue(op, out var comparison))
        {
            return new TreeNode(Factory(comparison, "Expression,Expression", left.Tree, right.Tree), PrimType.Bool);
        }

        if (!Arithmetic.TryGetValue(op, out var arithmetic))
        {
            at.AddError($"The operator '{op}' cannot be used in an expression tree");
            return null;
        }

        var result = left.Type;
        if (left.Type is TypeDefOrSpec { IsEnum: false } custom && !IsNumber(left.Type)
            && !SameType(left.Type, PrimType.Bool))
        {
            var method = Utils.StaticMethods(custom).FirstOrDefault(candidate => candidate.Name == arithmetic.Operator);
            if (method is null)
            {
                at.AddError($"The type '{left.Type.Name}' has no operator '{op}'");
                return null;
            }

            result = method.ReturnType;
        }

        if (op == "**")
        {
            var power = new TreeNode(Factory("Power", "Expression,Expression", Convert(left, PrimType.Double).Tree,
                Convert(right, PrimType.Double).Tree), PrimType.Double);
            return Convert(power, result);
        }

        return new TreeNode(Factory(arithmetic.Factory, "Expression,Expression", left.Tree, right.Tree), result);
    }

    private static bool IsNumber(TypeDesc type) =>
        type.IsInt() || type.Kind == PrimType.Single.Kind || type.Kind == PrimType.Double.Kind;

    // Brings both operands to one type: small integers are computed as i32, and the narrower side is widened.
    private (TreeNode, TreeNode) Promote(TreeNode left, TreeNode right)
    {
        static bool IsSmall(TypeDesc type) => type.Kind == PrimType.Byte.Kind || type.Kind == PrimType.SByte.Kind
            || type.Kind == PrimType.Int16.Kind || type.Kind == PrimType.UInt16.Kind || type.Kind == PrimType.Char.Kind;

        if (IsSmall(left.Type))
        {
            left = Convert(left, PrimType.Int32);
        }

        if (IsSmall(right.Type))
        {
            right = Convert(right, PrimType.Int32);
        }

        if (SameType(left.Type, right.Type))
        {
            return (left, right);
        }

        if (ImplicitTypeCastTable.CanAssignTo(right.Type, left.Type))
        {
            return (left, Convert(right, left.Type));
        }

        return ImplicitTypeCastTable.CanAssignTo(left.Type, right.Type)
            ? (Convert(left, right.Type), right)
            : (left, right);
    }

    private TreeNode? BuildAssign(BinaryOperatorExpression assign, string? op)
    {
        var target = Build(assign.Left);
        var value = target is null ? null : Build(assign.Right, target.Type);
        if (target is null || value is null)
        {
            return null;
        }

        if (op is not null)
        {
            value = Combine(op, target, value, assign);
        }

        value = value is null ? null : Coerce(value, target.Type, assign);
        return value is null
            ? null
            : new TreeNode(Factory("Assign", "Expression,Expression", target.Tree, value.Tree), target.Type);
    }

    private TreeNode? BuildUnary(UnaryOperatorExpression unary)
    {
        var factory = unary.Operator switch { "!" => "Not", "-" => "Negate", "~" => "OnesComplement", _ => null };
        if (factory is null)
        {
            return Unsupported(unary);
        }

        return Build(unary.Operand) is { } operand
            ? new TreeNode(Factory(factory, "Expression", operand.Tree), operand.Type)
            : null;
    }

    private TreeNode? BuildTernary(TernaryExpression ternary, TypeDesc? expected)
    {
        var test = Build(ternary.Condition);
        var whenTrue = Build(ternary.WhenTrue, expected);
        var whenFalse = whenTrue is null ? null : Build(ternary.WhenFalse, whenTrue.Type);
        if (test is null || whenTrue is null || whenFalse is null)
        {
            return null;
        }

        whenFalse = Coerce(whenFalse, whenTrue.Type, ternary.WhenFalse);
        return whenFalse is null
            ? null
            : new TreeNode(Factory("Condition", "Expression,Expression,Expression", test.Tree, whenTrue.Tree,
                whenFalse.Tree), whenTrue.Type);
    }

    private TreeNode? BuildCast(CastExpression cast)
    {
        var type = Utils.GetTypeFromNode(cast.Type, compilation.Method.Definition.DeclaringType, cast,
            compilation.Method.GenericParams);
        if (type is null)
        {
            cast.AddError("The type of this conversion is not known");
            return null;
        }

        return Build(cast.Value) is { } value ? Convert(value, type) : null;
    }

    // `[a, b]` is a NewArrayInit node. A `T[]` is an immutable array, which is created from that array.
    private TreeNode? BuildCollection(CollectionExpression collection, TypeDesc? expected)
    {
        var elementType = expected switch
        {
            ArrayType array => array.ElemType,
            TypeSpec { Definition.Name: "ImmutableArray`1" } immutable => immutable.GenericParams[0],
            _ => null
        };
        if (expected is not null && elementType is null)
        {
            return Unsupported(collection);
        }

        var elements = new List<Value>();
        foreach (var node in collection.Elements)
        {
            var element = Build(node, elementType);
            elementType ??= element?.Type;
            element = element is null ? null : Coerce(element, elementType!, node);
            if (element is null)
            {
                return null;
            }

            elements.Add(element.Tree);
        }

        if (elementType is null)
        {
            return Unsupported(collection);
        }

        var created = new TreeNode(Factory("NewArrayInit", "Type,Expression[]", TypeOfValue(elementType),
            ExpressionArray(elements)), elementType.CreateArray());
        if (expected is ArrayType)
        {
            return created;
        }

        var result = expected ?? ConversionRules.ImmutableArrayOf(elementType, compilation.Driver.Compilation.Module);
        return CallByName(Import(typeof(System.Collections.Immutable.ImmutableArray)), "Create", [elementType],
            [created], result);
    }

    // A lambda inside the tree. An Expression<D> receives it quoted, a delegate type receives it as a nested lambda.
    private TreeNode? BuildNestedLambda(LambdaExpression lambda, TypeDesc? expected)
    {
        // A lambda as a tree is experimental, even inside the short form, so the language version must allow it.
        var version = LanguageVersion.TryParse(compilation.Driver.Settings.LangVersion, out var parsed)
            ? parsed
            : LanguageVersion.Latest;
        if (!version.Allows(LanguageFeatures.ExpressionTrees))
        {
            lambda.AddError(LanguageFeatures.ExpressionTrees.UnavailableInVersionMessage(version));
            return null;
        }

        var quoted = expected is TypeSpec { Definition.Name: "Expression`1" };
        var delegateType = quoted ? ((TypeSpec)expected!).GenericParams[0] : expected;
        if (delegateType is null)
        {
            lambda.AddError("A lambda in an expression tree needs a delegate type to bind to");
            return null;
        }

        var built = BuildLambda(lambda, lambda.Parameters.ToList(), lambda.Body, delegateType,
            (body, parameters) => Factory("Lambda", "Type,Expression,ParameterExpression[]", TypeOfValue(delegateType),
                body, parameters));
        if (built is null)
        {
            return null;
        }

        return quoted ? new TreeNode(Factory("Quote", "Expression", built.Tree), expected!) : built;
    }
}
