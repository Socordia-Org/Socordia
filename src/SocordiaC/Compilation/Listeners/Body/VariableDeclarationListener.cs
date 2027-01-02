using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Scoping.Items;


namespace SocordiaC.Compilation.Listeners.Body;

public class VariableDeclarationListener : Listener<BodyCompilation, AstNode, VariableStatement>
{
    protected override void ListenToNode(BodyCompilation context, VariableStatement node)
    {
        // The declared type is resolved before the value, so `default` and other values that leave the type open can
        // take it.
        TypeDesc? declared = null;
        if (node.Type is not NoTypeName)
        {
            // Aliases are resolved here because the module-level lookup has no scope to find them in.
            var declaredName = node.Type is SimpleTypeName simple && node.Type is not GenericTypeName ? simple : null;
            var declaredNode = declaredName != null && context.Scope.TryGetTypeAlias(declaredName.Name, out var alias)
                ? alias!
                : node.Type;

            declared = Utils.GetTypeFromNode(declaredNode, context.Method.Definition.DeclaringType, declaredNode,
                context.Method.GenericParams)!;

            // An unknown type also resolves to `none`, and has its own error on the type.
            if (declared == PrimType.Void && !declaredNode.Errors.Any())
            {
                node.AddError("A variable cannot have the type none");
                return;
            }
        }

        // A declaration without a value holds the default of its type, as a field does. Without a type there is nothing to
        // default to, so the value stays `none` and is reported below.
        if (node.Initializer is EmptyNode && declared is null)
        {
            node.AddError("Cannot infer the type of variable from none; add an explicit type");
            return;
        }

        // A tuple literal written with names must use the names of a declared tuple type. Without names it takes them.
        if (node.Type is TupleTypeName { ElementNames.Count: > 0 } declaredTuple
            && node.Initializer is TupleLiteral { ElementNames: var literalNames }
            && literalNames.Any(name => name is not null))
        {
            var declaredNames = declaredTuple.ElementNames;
            if (!literalNames.SequenceEqual(declaredNames))
            {
                node.Initializer.AddError(
                    $"Tuple element names ({string.Join(", ", literalNames.Select(n => n ?? "_"))}) do not match " +
                    $"the declared names ({string.Join(", ", declaredNames.Select(n => n ?? "_"))})");
                return;
            }
        }

        var value = node.Initializer is EmptyNode
            ? declared == PrimType.Void ? new Undef(PrimType.Void) : Utils.CreateZeroOf(declared!, context)
            : Utils.CreateValue(node.Initializer, context, expected: declared);
        if (value is Instruction { Block: null } instr)
        {
            context.Builder.Emit(instr);
        }

        var tags = declared is not null
            ? TagChecks.TagsOf(node.Type, declared, context.Method.Definition.DeclaringType)
            : [];

        TypeDesc type;
        if (declared is not null)
        {
            type = declared;

            // A value that failed to compile has no type to check against. The variable is still declared with the
            // written type, so a later use of its name does not report a second, unrelated error.
            if (value is Undef)
            {
                var failed = context.Method.Body!.CreateVar(declared, node.Name);
                if (!context.Scope.Add(new VariableScopeItem
                    {
                        Slot = failed, Name = node.Name, IsMutable = node.IsMutable, Tags = tags
                    }))
                {
                    node.AddError($"The name '{node.Name}' is already declared");
                }

                return;
            }

            // A unit group declares its base unit, so a value in another unit of the group is converted to it.
            if (type is TypeDef declaredUnit && declaredUnit.IsUnitType() && value.ResultType is TypeDef valueUnit
                && valueUnit.IsUnitType() && valueUnit != declaredUnit)
            {
                value = Utils.ConvertUnitValue(valueUnit, declaredUnit, value, context) ?? value;
            }

            if (type != value.ResultType)
            {
                // A value of a derived type fits the declared base type, `MemoryStream` into `Stream` for instance; a
                // narrower number is widened and a value type is boxed into `obj`.
                var fitsUnion = (type is TypeDef union && DisjunctionTypes.IsUnion(union) && DisjunctionTypes.Accepts(union, value.ResultType))
                    || Utils.FitsDeclaredUnion(type, value.ResultType);
                if (!fitsUnion && !ImplicitTypeCastTable.CanAssignTo(value.ResultType, type))
                {
                    // Storing a mismatched value would fail IR verification and hide this error, so stop here.
                    var expectedName = node.Type is UnitTypeName unitName ? "unit " + unitName.Unit.Name : node.Type.ToString();
                    var actual = value.ResultType.Name;
                    node.Type.AddError($"Type mismatch: declared '{expectedName}' but value is '{actual}'");
                    return;
                }

                value = Utils.ConvertTo(value, type, context);
            }
        }
        else
        {
            type = value.ResultType;

            // `none` has no value type, so an untyped variable cannot be inferred from it.
            if (value is ConstNull || type.Kind == PrimType.Void.Kind)
            {
                node.AddError("Cannot infer the type of variable from none; add an explicit type");
                return;
            }
        }

        if (value is ConstNull && !node.IsMutable && !node.IsUsingDeclaration)
        {
            node.AddError("Cannot declare a non mutable variable with a null value");
        }

        TagChecks.Validate(value, tags, type, node.Initializer, context, isParameter: false, node.Name, null);

        if (node.IsUsingDeclaration && value is not ConstNull && !ImplementsDisposable(type, context))
        {
            node.Initializer.AddError("The value of a using declaration must implement System.IDisposable");
            return;
        }

        // A variable a lambda reads lives in a box, so the lambda and this function share it. The box is created here, so
        // each run of the declaration gets its own variable, as a `let` in a loop does.
        if (context.CapturedNames.Contains(node.Name))
        {
            var (box, valueField) = CapturedBoxes.Create(context, type, node.Name);
            var boxSlot = context.Method.Body!.CreateVar(box, node.Name);
            var item = new VariableScopeItem
            {
                Slot = boxSlot, Name = node.Name, IsMutable = node.IsMutable, BoxField = valueField, Tags = tags,
                IsUsingDeclaration = node.IsUsingDeclaration
            };
            if (!context.Scope.Add(item))
            {
                node.AddError($"The name '{node.Name}' is already declared");
                return;
            }

            context.Builder.CreateStore(boxSlot, context.Builder.CreateNewObj(box.FindMethod(".ctor")!, []));
            context.Builder.CreateFieldStore(valueField, context.Builder.CreateLoad(boxSlot), value);
            return;
        }

        var slot = context.Method.Body!.CreateVar(type, node.Name);

        // A name is declared once per block. A second declaration in the same block would be dropped silently, so it is
        // reported instead; a nested block still shadows the name of the outer one.
        if (!context.Scope.Add(new VariableScopeItem
            {
                Slot = slot, Name = node.Name, IsMutable = node.IsMutable, Tags = tags,
                ElementNames = ElementNamesOf(node, value),
                IsUsingDeclaration = node.IsUsingDeclaration
            }))
        {
            node.AddError($"The name '{node.Name}' is already declared");
            return;
        }

        context.Builder.CreateStore(slot, value);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, VariableStatement node)
    {
        return false;
    }

    private static bool ImplementsDisposable(TypeDesc type, BodyCompilation context)
    {
        var disposable = context.Driver.Compilation.Module.Resolver.Import(typeof(System.IDisposable));

        if (type.Name == disposable.Name && type.Namespace == disposable.Namespace)
            return true;

        for (TypeDefOrSpec? current = type as TypeDefOrSpec; current is not null;
             current = current.BaseType as TypeDefOrSpec)
        {
            if (current.Interfaces.Any(interfaceType =>
                    interfaceType.Name == disposable.Name && interfaceType.Namespace == disposable.Namespace))
                return true;
        }

        return type is TypeDefOrSpec contracted
            && contracted.Interfaces.Any(interfaceType => ImplementsDisposableInterface(interfaceType, disposable));
    }

    private static bool ImplementsDisposableInterface(TypeDesc type, TypeDesc disposable)
    {
        if (type.Name == disposable.Name && type.Namespace == disposable.Namespace)
            return true;

        return type is TypeDefOrSpec contracted
            && contracted.Interfaces.Any(interfaceType =>
                interfaceType.Name == disposable.Name && interfaceType.Namespace == disposable.Namespace);
    }

    // The element names a variable carries: those of its written tuple type, or, for `let p = make()`, those of the
    // return type of the function `make` declared in this compilation. A name shared by two functions is not used,
    // because the call could mean either of them.
    private static List<string?>? ElementNamesOf(VariableStatement node, Value value)
    {
        if (node.Type is TupleTypeName { ElementNames.Count: > 0 } written)
        {
            return [.. written.ElementNames];
        }

        if (node.Type is not NoTypeName)
        {
            return null;
        }

        // A function of this compilation: its declared return type names the elements.
        if (node.Initializer is CallExpression { Callee: Identifier callee })
        {
            var candidates = Mappings.AllFunctions()
                .Where(entry => entry.Node.Signature.Name.Name == callee.Name)
                .Select(entry => entry.Node.Signature.ReturnType)
                .Distinct()
                .ToList();

            if (candidates.Count == 1 && candidates[0] is TupleTypeName { ElementNames.Count: > 0 } returned)
            {
                return [.. returned.ElementNames];
            }
        }

        // A function of another assembly: its return value carries TupleElementNamesAttribute, which names the elements.
        if (value is Instruction { } call && call is CallInst { Method: { } method })
        {
            return ImportedTupleElementNames(method);
        }

        return null;
    }

    // The element names the TupleElementNamesAttribute of a method's return value gives, or null when it has none.
    private static List<string?>? ImportedTupleElementNames(MethodDesc method)
    {
        var definition = method switch
        {
            MethodDef def => def,
            MethodSpec spec => spec.Definition,
            _ => null
        };

        var attribute = definition?.ReturnParam?.GetCustomAttribs(false)
            .FirstOrDefault(data => data.Type.Name == "TupleElementNamesAttribute");

        return attribute?.Args.FirstOrDefault() is string[] names && names.Length > 0
            ? [.. names.Select(name => string.IsNullOrEmpty(name) ? null : name)]
            : null;
    }
}