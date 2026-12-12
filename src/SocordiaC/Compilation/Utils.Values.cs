using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation;

public partial class Utils
{
    private static Value CreateTypeOf(TypeOfExpression typeOf, BodyCompilation compilation)
    {
        var type = GetTypeFromNode(typeOf.Type, compilation.Driver.Compilation.Module)!;

        var ldToken = compilation.Builder.Emit(new CilIntrinsic.LoadHandle(compilation.Method.Module.Resolver, type));

        var typeType = compilation.Builder.Resolver.Import(typeof(Type));
        var fromTokenMethod = typeType.FindMethod("GetTypeFromHandle")!;

        return new CallInst(fromTokenMethod, [ldToken]);
    }

    private static Value CreateCall(CallExpression call, BodyCompilation compilation)
    {
        var listener = new CallExpressionListener(false);
        listener.Listen(compilation, call);

        return listener.CallInstruction;
    }

    private static Value CreateDefault(DefaultLiteral def, BodyCompilation compilation)
    {
        var type = GetTypeFromNode(def.Type, compilation.Driver.Compilation.Module)!;

        if (type.TryGetOperator("default", out var method))
        {
            return compilation.Builder.CreateCall(method!);
        }

        return compilation.Builder.CreateDefaultOf(type);
    }

    public static Value CreateLiteral(object literalValue)
    {
        return literalValue switch
        {
            bool b => ConstInt.Create(PrimType.Bool, b ? 1 : 0),
            byte by => ConstInt.CreateI(by),
            short s => ConstInt.CreateI(s),
            int i => ConstInt.CreateI(i),
            long l => ConstInt.CreateL(l),
            float f => ConstFloat.CreateD(f),
            double d => ConstFloat.CreateD(d),
            string str => ConstString.Create(str),
            char c => ConstInt.CreateI(c),
            null => ConstNull.Create(),
            _ => throw new NotImplementedException()
        };
    }

    public static Value CreateValue(AstNode valueNode, BodyCompilation compilation, bool shouldLoad = true)
    {
        return valueNode switch
        {
            LiteralNode literal => CreateLiteral(literal.Value),
            DefaultLiteral def => CreateDefault(def, compilation),
            CallExpression call => CreateCall(call, compilation),
            TypeOfExpression typeOf => CreateTypeOf(typeOf, compilation),
            UnaryOperatorExpression unary => CreateUnary(unary, compilation),
            BinaryOperatorExpression binary => CreateBinary(binary, compilation),
            Identifier id => ConvertIdentifier(id, compilation, shouldLoad),
            // `none` has no value; only a none-returning function may return it.
            NoneLiteral => new Undef(PrimType.Void),
            CastExpression cast => CreateCast(cast, compilation),
            UnitLiteral unitLiteral => CreateUnitLiteral(unitLiteral, compilation),
            _ => throw new NotImplementedException()
        };
    }

    private static Value ConvertIdentifier(Identifier id, BodyCompilation compilation, bool shouldLoad)
    {
        if (compilation.Scope.TryGet<ScopeItem>(id.Name, out var item))
        {
            switch (item)
            {
                case VariableScopeItem var:
                    return shouldLoad ? compilation.Builder.CreateLoad(var.Slot) : var.Slot;
                case ParameterScopeItem p:
                    return p.Arg;
            }
        }

        id.AddError(id.Name + " not found");
        return new Undef(PrimType.Void);
    }

    // Multiplies or divides a unit by a plain number: the number is converted to the raw type, the unit keeps its type.
    private static Value CreateUnitScalar(string op, TypeDef unit, Value unitValue, Value scalar, BodyCompilation compilation)
    {
        var valueField = unit.Fields.Single(f => f.Name == "value__");
        var rawUnit = compilation.Builder.CreateFieldLoad(valueField, unitValue);
        var rawScalar = compilation.Builder.Emit(new ConvertInst(scalar, valueField.Type));

        var raw = op == "*"
            ? compilation.Builder.CreateMul(rawUnit, rawScalar)
            : compilation.Builder.CreateFDiv(rawUnit, rawScalar);
        return compilation.Builder.CreateNewObj(unit.FindMethod(".ctor"), raw);
    }

    // Adds or subtracts two values of the same unit on their raw value__ fields and wraps the result again.
    private static Value CreateUnitArithmetic(string op, TypeDef unit, Value left, Value right, BodyCompilation compilation)
    {
        var valueField = unit.Fields.Single(f => f.Name == "value__");
        var rawLeft = compilation.Builder.CreateFieldLoad(valueField, left);
        var rawRight = compilation.Builder.CreateFieldLoad(valueField, right);

        var raw = op == "+"
            ? compilation.Builder.CreateAdd(rawLeft, rawRight)
            : compilation.Builder.CreateSub(rawLeft, rawRight);

        var ctor = unit.FindMethod(".ctor");
        return compilation.Builder.CreateNewObj(ctor, raw);
    }

    // A literal such as 12<km/h>: the number becomes the raw value of the unit type named by the literal.
    private static Value CreateUnitLiteral(UnitLiteral literal, BodyCompilation compilation)
    {
        var module = compilation.Driver.Compilation.Module;
        // Units are created with ToPascalCase, so the literal's name is converted the same way.
        var name = ParsingUtils.ToPascalCase(literal.Unit);
        var unit = module.FindType(compilation.Driver.GetNamespaceOf(literal), name)
            ?? FindInReferencesPublic(module, name);
        if (unit is null)
        {
            literal.AddError("Unit not found");
            return new Undef(PrimType.Void);
        }

        var valueField = unit.Fields.Single(f => f.Name == "value__");
        var raw = compilation.Builder.Emit(new ConvertInst(CreateValue(literal.Value, compilation), valueField.Type));

        return compilation.Builder.CreateNewObj(unit.FindMethod(".ctor"), raw);
    }

    private static Value CreateBinary(BinaryOperatorExpression binary, BodyCompilation compilation)
    {
        var left = CreateValue(binary.Left, compilation);
        var right = CreateValue(binary.Right, compilation);

        // Multiplying two units has no defined result unit (m * dm is an area, not m or dm). Reject it instead
        // of guessing; the result type can be named with `as` once a rule exists.
        if (binary.Operator == "*" && left.ResultType is TypeDef productLeft && productLeft.IsUnitType()
            && right.ResultType is TypeDef productRight && productRight.IsUnitType())
        {
            binary.AddError($"Cannot multiply two units ('{productLeft.Name}' and '{productRight.Name}'); the result unit is not defined");
            return left;
        }

        // Different units combine only through a conversion rule from the right unit to the left one.
        if (left.ResultType is TypeDef leftUnit && right.ResultType is TypeDef rightUnit
            && leftUnit.IsUnitType() && rightUnit.IsUnitType() && leftUnit != rightUnit)
        {
            var converted = TryConvertUnit(rightUnit, leftUnit, right, compilation);
            if (converted is null)
            {
                binary.AddError($"Cannot apply '{binary.Operator}' to units '{leftUnit.Name}' and '{rightUnit.Name}' without a conversion rule");
                return left;
            }

            return CreateBinaryValues(binary, left, converted, compilation);
        }

        return CreateBinaryValues(binary, left, right, compilation);
    }

    // `value as <type>`: converts a unit value to the target unit through its rules. Other casts are not supported yet.
    private static Value CreateCast(CastExpression cast, BodyCompilation compilation)
    {
        var value = CreateValue(cast.Value, compilation);

        // Units are found in the namespace of the cast, the same way parameter types are.
        var globals = compilation.Driver.GetGlobalsType(compilation.Driver.GetNamespaceOf(cast));
        var target = GetTypeFromNode(cast.Type, globals);

        if (value.ResultType is TypeDef source && source.IsUnitType() && target is TypeDef targetUnit
            && targetUnit.IsUnitType() && source != targetUnit)
        {
            var converted = TryConvertUnit(source, targetUnit, value, compilation);
            if (converted is not null)
            {
                return converted;
            }

            cast.AddError($"Cannot convert '{source.Name}' to '{targetUnit.Name}' without a conversion rule");
            return value;
        }

        if (value.ResultType == target)
        {
            return value;
        }

        cast.AddError($"Cannot cast '{value.ResultType.Name}' to '{target.Name}'");
        return value;
    }

    // Converts a unit value to another unit by calling the conversion rule ConvertTo<target>, if one exists.
    private static Value? TryConvertUnit(TypeDef from, TypeDef to, Value value, BodyCompilation compilation)
    {
        // The rules of a referenced library live on that library's Globals, not on the target unit's namespace.
        var module = compilation.Driver.Compilation.Module;
        // FindType only searches this module; the resolver also finds types in referenced assemblies.
        var globalsCandidates = new[] { to.Namespace }.Concat(ReferenceNamespacesFor(module)).Distinct().ToList();
        var globals = globalsCandidates
            .Select(ns => module.Resolver.FindType($"{ns}.Globals") as TypeDef)
            .FirstOrDefault(g => g is not null && FindConversionPath(g, from.Name, to.Name) is not null);
        if (globals is null)
        {
            return null;
        }

        // Every ConvertTo<unit> method is one edge from its parameter unit to its return unit. A missing
        // path yields null instead of an exception.
        var path = FindConversionPath(globals, from.Name, to.Name);
        if (path is null)
        {
            return null;
        }

        var current = value;
        foreach (var convert in path)
        {
            // The rule may live in a referenced assembly, where its unit parameter is a distinct type
            // with the same name; re-wrap the raw value so the argument matches the parameter type.
            var parameterType = convert.Params[0].Type as TypeDef;
            if (parameterType is not null && current.ResultType is TypeDef argType && argType != parameterType
                && argType.IsUnitType() && parameterType.IsUnitType())
            {
                current = ReturnStatementListener.WrapRaw(compilation, current, parameterType);
            }

            current = compilation.Builder.CreateCall(convert, current);
        }

        return current;
    }

    // The name of a type without its namespace, e.g. "Socordia.Base.M" -> "M".
    private static string SimpleName(TypeSig type)
    {
        var full = type.ToString();
        var dot = full.LastIndexOf('.');
        return dot < 0 ? full : full[(dot + 1)..];
    }

    // Breadth-first search over the rule edges. Returns the rule methods to call in order, or null when
    // the target is unreachable. Shortest path first, so the chain is the shortest one.
    private static List<MethodDef>? FindConversionPath(TypeDef globals, string from, string to)
    {
        var edges = globals.Methods
            .Where(m => m.Name.ToString().StartsWith("ConvertTo") && m.Params.Count() == 1)
            .ToList();

        var previous = new Dictionary<string, (string Unit, MethodDef Rule)>();
        var queue = new Queue<string>();
        queue.Enqueue(from);
        var visited = new HashSet<string> { from };

        while (queue.Count > 0)
        {
            var unit = queue.Dequeue();
            if (unit == to)
            {
                break;
            }

            // Compare simple names: a unit from a referenced library has its namespace in the full type name.
            foreach (var rule in edges.Where(m => SimpleName(m.Params.First().Type) == unit))
            {
                var next = SimpleName(rule.ReturnType);
                if (visited.Add(next))
                {
                    previous[next] = (unit, rule);
                    queue.Enqueue(next);
                }
            }
        }

        if (!previous.ContainsKey(to))
        {
            return null;
        }

        var path = new List<MethodDef>();
        for (var unit = to; unit != from; unit = previous[unit].Unit)
        {
            path.Insert(0, previous[unit].Rule);
        }

        return path;
    }

    private static Value CreateBinaryValues(BinaryOperatorExpression binary, Value left, Value right, BodyCompilation compilation)
    {
        if (left.ResultType is TypeDef unit && unit.IsUnitType() && left.ResultType == right.ResultType
            && (binary.Operator == "+" || binary.Operator == "-"))
        {
            return CreateUnitArithmetic(binary.Operator, unit, left, right, compilation);
        }

        // unit * number, number * unit and unit / number scale the unit and keep its type.
        if (left.ResultType is TypeDef scaledUnit && scaledUnit.IsUnitType() && right.ResultType is PrimType
            && (binary.Operator == "*" || binary.Operator == "/"))
        {
            return CreateUnitScalar(binary.Operator, scaledUnit, left, right, compilation);
        }
        if (binary.Operator == "*" && right.ResultType is TypeDef scaledRight && scaledRight.IsUnitType()
            && left.ResultType is PrimType)
        {
            return CreateUnitScalar("*", scaledRight, right, left, compilation);
        }

        if (left.ResultType.TryGetOperator(binary.Operator, out var method, left.ResultType, right.ResultType))
        {
            return compilation.Builder.CreateCall(method!);
        }

        return binary.Operator switch
        {
            "+" => compilation.Builder.CreateAdd(left, right),
            "-" => compilation.Builder.CreateSub(left, right),
            "*" => compilation.Builder.CreateMul(left, right),
            "/" => compilation.Builder.CreateFDiv(left, right),
            "==" => compilation.Builder.CreateEq(left, right),
            "!=" => compilation.Builder.CreateNe(left, right),
            "<" => compilation.Builder.CreateCmp(CompareOp.Slt, left, right),
            ">" => compilation.Builder.CreateCmp(CompareOp.Sgt, left, right),
            "<=" => compilation.Builder.CreateCmp(CompareOp.Sle, left, right),
            ">=" => compilation.Builder.CreateCmp(CompareOp.Sge, left, right),
            _ => throw new InvalidOperationException($"Unsupported binary operator '{binary.Operator}'")
        };
    }

    private static Value CreateUnary(UnaryOperatorExpression unary, BodyCompilation compilation)
    {
        var left = CreateValue(unary.Operand, compilation);
        if (left.ResultType.TryGetOperator(unary.Operator, out var method, left.ResultType))
        {
            return compilation.Builder.CreateCall(method!);
        }

        return unary.Operator switch
        {
            "+" => left,
            "-" when left.ResultType.IsInt() && unary.Kind == UnaryOperatorKind.Prefix => compilation.Builder.Emit(
                new UnaryInst(UnaryOp.Neg, left)),
            "-" when left.ResultType.IsFloat() && unary.Kind == UnaryOperatorKind.Prefix => compilation.Builder.Emit(
                new UnaryInst(UnaryOp.FNeg, left)),
            "!" when unary.Kind == UnaryOperatorKind.Prefix => compilation.Builder.Emit(
                new UnaryInst(UnaryOp.Not, left)),
            "*" when unary.Kind == UnaryOperatorKind.Prefix => compilation.Builder.CreateLoad(left),
            _ => throw new InvalidOperationException()
        };
    }
}