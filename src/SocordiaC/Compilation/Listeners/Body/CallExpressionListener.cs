using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Library;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Collections.Immutable;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners.Body;

public partial class CallExpressionListener(bool shouldEmit, TypeDesc? expected = null)
    : Listener<BodyCompilation, AstNode, CallExpression>
{
    // The value of the call, or an instruction that still has to be emitted. Null when the call was reported as an
    // error, in which case the caller stands in `none`.
    public Value? CallInstruction;

    protected override void ListenToNode(BodyCompilation context, CallExpression node)
    {
        // `new(...)` without a type takes the type the value is expected to have, so `let k: Obj = new(1, 2)` calls the
        // constructor of Obj.
        if (node.Callee.Name == "new" && node.Parent is not BinaryOperatorExpression { Operator: "::" }
            && expected is TypeDefOrSpec target && !target.IsInterface && target.Methods.Any(m => m.IsConstructor))
        {
            CallInstruction = BuildExpectedConstructor(context, node, target);
            return;
        }

        // A delegate held in a variable is invoked, as `add(2, 3)` is, before the name is looked up as a function.
        if (Utils.TryInvokeDelegateByName(node, context) is { } invoked)
        {
            if (shouldEmit && invoked is Instruction { Block: null } instruction)
            {
                context.Builder.Emit(instruction);
            }

            CallInstruction = invoked;
            return;
        }

        if (node.Arguments.Any(argument => argument is NamedArgument))
        {
            ListenToNamedCall(context, node);
            return;
        }

        // Without names the mapping is the identity, so a positional call is compiled exactly as before.
        var binding = ArgumentOrderFor(node, context);
        if (binding is null)
        {
            return;
        }

        // A parameter type of the target function gives an argument such as `List::new()` its type arguments.
        var expectedArguments = ExpectedArgumentTypes(context, node);
        var evaluated = new Value[binding.Length];
        for (var source = 0; source < binding.Length; source++)
        {
            var parameterIndex = binding[source].Parameter;
            evaluated[source] = Utils.CreateValue(binding[source].Node, context,
                expected: expectedArguments is { } expected && parameterIndex < expected.Length ? expected[parameterIndex] : null);
        }

        // The values go to their parameters; a parameter the call leaves out is not in the list, so it is filled later.
        var length = binding.Length == 0 ? 0 : binding.Max(b => b.Parameter) + 1;
        Value[] args = new Value[length];
        for (var source = 0; source < binding.Length; source++)
        {
            args[binding[source].Parameter] = evaluated[source];
        }

        // A `&` parameter needs the address of a variable. A literal or a call result has none, so it is reported here
        // instead of failing later in the IR verification. The variable must also be mutable storage.
        for (var source = 0; source < binding.Length; source++)
        {
            var parameterIndex = binding[source].Parameter;
            if (expectedArguments is not { } parameters || parameterIndex >= parameters.Length
                || parameters[parameterIndex] is not ByrefType)
            {
                continue;
            }

            var value = evaluated[source];
            if (value is not LoadInst && value.ResultType is not ByrefType)
            {
                binding[source].Node.AddError("A value that is not a variable cannot be passed to a reference parameter");
            }
            else if (!Mutability.IsMutableStorage(binding[source].Node, context))
            {
                binding[source].Node.AddError(
                    "An immutable value cannot be passed to a reference parameter; store it in a mutable variable first");
            }
        }

        // An argument that is itself a call is an instruction of its own, so it is attached to the block before the call
        // that reads its value. Without this the value stays unattached and the IR rejects it.
        foreach (var argument in args)
        {
            if (argument is Instruction { Block: null } instruction)
            {
                context.Builder.Emit(instruction);
            }
        }

        // An argument that is none failed where it was read, and that error is already reported. A call with such an
        // argument is not built, since the IR would reject the value that has no type.
        if (args.Any(argument => argument is Undef))
        {
            return;
        }

        if (CreateStaticExternalCall(context, node, args))
        {
            return;
        }

        if (CreateInstanceCall(context, node, args))
        {
            return;
        }

        if (CreateStaticContainingTypeCalls(context, node, args))
        {
            return;
        }

        if (CreatePrintCalls(context, node, args))
        {
            return;
        }

        // Reported once, here. A name that exists but matches no overload is an argument mismatch; a name that
        // does not exist at all is an unknown function.
        var containing = context.ContainingType;
        var exists = containing.Methods.Any(m => m.Name == node.Callee.Name);

        // A type argument list that stops short of a parameter without a default names that parameter, because that is
        // the reason the call cannot be specialized.
        if (exists && MissingTypeArgumentWithoutDefault(node, containing) is { } missing)
        {
            node.AddError($"Generic function '{node.Callee}' needs {missing.Count} type argument(s); " +
                          $"'{missing.Parameter}' has no default");
            return;
        }

        node.AddError(exists
            ? $"No matching overload of '{node.Callee}' for the given argument types"
            : $"Function {node.Callee} not found");
    }

    // The parameter types a call is likely to receive, found from its name and argument count before the arguments
    // themselves are compiled. The receiver is not evaluated, so finding its type has no side effects.
    private static TypeDesc?[]? ExpectedArgumentTypes(BodyCompilation context, CallExpression node)
    {
        var count = node.Arguments.Count();

        if (node.Parent is BinaryOperatorExpression access && ReferenceEquals(access.Right, node))
        {
            if (access.Operator == "::")
            {
                var type = ResolveType(access.Left, context);
                if (type is null)
                {
                    // `module::function(...)`: the left names a module, so its free functions give the expected types.
                    var moduleName = Utils.TypeNameOf(access.Left)?.ToString();
                    if (moduleName is null)
                    {
                        return null;
                    }

                    var moduleCandidates = ModuleStaticMethods(context, moduleName)
                        .Where(m => m.Name == node.Callee.Name && Utils.AcceptsArgumentCount(m, count, 0));

                    return ExpectedParameters(ExpectedCandidates(node, moduleCandidates, context), node, context, 0);
                }

                // A primitive such as `string` has no member list of its own; its statics can only be extension methods.
                IEnumerable<MethodDesc> members = type is GenericParamType parameter
                    ? ConstraintStaticMethods(parameter, node.Callee.Name)
                    : type is TypeDefOrSpec declared
                        ? TypeMethods(declared).Concat(ExtensionMethods.StaticMembersFor(type, node))
                        : ExtensionMethods.StaticMembersFor(type, node);

                if (node.Callee.Name == "new")
                {
                    return ExpectedParameters(members
                        .Where(m => m.IsConstructor && Utils.AcceptsArgumentCount(m, count, 1)), node, context, 1);
                }

                return ExpectedParameters(ExpectedCandidates(node, members
                    .Where(m => m.Name == node.Callee.Name && m.IsStatic && Utils.AcceptsArgumentCount(m, count, 0)),
                    context), node, context, 0);
            }

            if (access.Operator == ".")
            {
                var receiver = Utils.TypeOf(access.Left, context);
                var type = receiver is TypeDefOrSpec ? receiver : Utils.ImportRuntimeType(receiver, context);

                return type is null
                    ? null
                    : ExpectedParameters(ExpectedCandidates(node, Utils.InstanceMethods(type)
                        .Where(m => m.Name == node.Callee.Name && !m.IsStatic && !m.IsConstructor
                                    && Utils.AcceptsArgumentCount(m, count, 1)), context), node, context, 1);
            }
        }

        var containing = context.ContainingType;
        var candidates = containing.Methods
            .Where(m => m.Name == node.Callee.Name && m.IsStatic && Utils.AcceptsArgumentCount(m, count, 0))
            .ToList();

        if (candidates.Count == 0)
        {
            var module = context.Driver.Compilation.Module;
            candidates = [.. Utils.ReferencedGlobalsTypes(module, node)
                .SelectMany(type => type.Methods.Where(m => m.Name == node.Callee.Name && m.IsStatic
                                                             && Utils.AcceptsArgumentCount(m, count, 0)))];
        }

        return ExpectedParameters(ExpectedCandidates(node, candidates, context), node, context, 0);
    }

    private static IEnumerable<MethodDesc> ExpectedCandidates(CallExpression node,
        IEnumerable<MethodDesc> methods, BodyCompilation context)
    {
        foreach (var method in methods)
        {
            var genericParameters = Utils.MethodTypeParameters(method);
            if (genericParameters.Count == 0)
            {
                if (node.TypeArguments.Count == 0)
                {
                    yield return method;
                }

                continue;
            }

            if (node.TypeArguments.Count == 0)
            {
                continue;
            }

            if (SpecializeExplicit(node, method, context, reportErrors: false) is { } specialized)
            {
                yield return specialized;
            }
        }
    }

    private static TypeDesc?[]? ExpectedParameters(IEnumerable<MethodDesc> methods, CallExpression node,
        BodyCompilation context, int receiverCount)
    {
        var arguments = node.Arguments.ToList();
        var candidates = methods.Where(m => m.ParamSig.Count >= arguments.Count + receiverCount).ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        var method = PreferredForTrees(candidates, arguments, context, receiverCount);
        return [.. Enumerable.Range(0, arguments.Count).Select(index => method.ParamSig[index + receiverCount].Type)];
    }

    private static bool IsTreeType(TypeDesc type) =>
        type is TypeSpec { Definition.Namespace: "System.Linq.Expressions", Definition.Name: "Expression`1" };

    // Among overloads of which some take a tree, one that takes the arguments as they are wins over one that takes an
    // argument as a tree, so `describe(i32)` is called before `describe(Expression<i32>)`.
    private static MethodDesc PreferredForTrees(List<MethodDesc> candidates, List<AstNode> arguments,
        BodyCompilation context, int receiverCount)
    {
        bool TakesTree(MethodDesc method) => Enumerable.Range(0, arguments.Count)
            .Any(index => IsTreeType(method.ParamSig[index + receiverCount].Type));

        if (candidates.Count == 1 || !candidates.Any(TakesTree))
        {
            return candidates[0];
        }

        var types = arguments
            .Select(argument => argument is LambdaExpression ? null : Utils.TypeOf(argument, context))
            .ToList();

        bool Fits(MethodDesc method, bool asTree) => types.Select((type, index) =>
        {
            var parameter = method.ParamSig[index + receiverCount].Type;
            // A lambda, which has no type of its own here, fits only a delegate or a tree parameter.
            if (type is null)
            {
                return IsTreeType(parameter)
                    ? asTree
                    : parameter is TypeDefOrSpec declared && Utils.IsDelegateClass(declared);
            }

            return ImplicitTypeCastTable.CanAssignTo(type, parameter)
                   || asTree && Utils.ValueTreeDelegate(parameter) is { } func
                             && ImplicitTypeCastTable.CanAssignTo(type, func.GenericParams[0]);
        }).All(fits => fits);

        return candidates.FirstOrDefault(method => Fits(method, asTree: false))
               ?? candidates.FirstOrDefault(method => Fits(method, asTree: true))
               ?? candidates[0];
    }

    protected override void AfterListenToNode(BodyCompilation context, CallExpression node)
    {
        if (CallInstruction is null)
        {
            // Already reported in ListenToNode; nothing to emit.
            return;
        }

        if (shouldEmit && CallInstruction is Instruction { Block: null } instruction)
        {
            context.Builder.Emit(instruction);
        }
    }

    private static (AstNode Node, int Parameter)[]? ArgumentOrderFor(CallExpression node, BodyCompilation context)
    {
        var arguments = node.Arguments.ToList();
        return [.. arguments.Select((argument, index) => (argument, index))];
    }

    private bool CreateStaticContainingTypeCalls(BodyCompilation context, CallExpression node, Value[] args)
    {
        var candidates = GetStaticMethodCandidates(node, args, context.ContainingType, context);

        // A free function of a referenced library stands in the `Globals` type of that library's namespace. The type of
        // the program is asked first, so its own function wins over one of a library with the same name.
        if (candidates.Length == 0)
        {
            candidates = GetReferencedFunctionCandidates(context, node, args);
        }

        if (candidates.Length == 0)
        {
            return false;
        }

        var method = candidates[0];
        CallInstruction = context.Builder.CreateCall(method,
            Utils.ConvertArguments(method, FillCallerArguments(method, node, args, context), 0, context));
        return true;
    }

    // A parameter marked with `@CallerArgumentExpression("name")` that the call leaves out takes the source text of the
    // argument named by the marker. An argument the call does pass keeps its own value, and a parameter whose named
    // argument is left out too keeps its declared default.
    private static Value[] FillCallerArguments(MethodDesc method, CallExpression node, Value[] args,
        BodyCompilation context, int receiverCount = 0)
    {
        if (method is not MethodDef definition || definition.Params.IsDefaultOrEmpty)
        {
            return args;
        }

        var arguments = node.Arguments.ToList();
        CheckConstantExpectedArguments(definition, node, arguments, context, receiverCount);
        CheckRegexArguments(definition, arguments, context, receiverCount);
        CheckTupleArgumentNames(definition, node, receiverCount);
        var parameterCount = definition.Params.Length - receiverCount;
        var filled = new Value[Math.Max(args.Length, parameterCount)];
        Array.Copy(args, filled, args.Length);

        for (var index = args.Length; index < parameterCount; index++)
        {
            var attribs = definition.Params[index + receiverCount].GetCustomAttribs(false);

            // The argument the marker names is found by its parameter, whether the call gave it by name or by position.
            if (CallerMarker(attribs, "CallerArgumentExpressionAttribute") is { } expressionOf)
            {
                var text = SourceTextBoundTo(definition, expressionOf, arguments, receiverCount);
                if (text is not null)
                {
                    filled[index] = Utils.CreateLiteral(text);
                }
            }
            else if (CallerMarker(attribs, "CallerArgumentNameAttribute") is { } nameOf)
            {
                var name = NameBoundTo(definition, nameOf, arguments, receiverCount);
                if (name is not null)
                {
                    filled[index] = Utils.CreateLiteral(name);
                }
            }
        }

        return TrimTrailingEmpty(filled);
    }

    // The source text of the argument that the call binds to the parameter with that name, or null when the call leaves
    // that parameter out. The receiver is not in the call's arguments, so positions count from the first parameter after it.
    private static string? SourceTextBoundTo(MethodDef definition, string parameterName, List<AstNode> arguments,
        int receiverCount)
    {
        var position = definition.Params.ToList().FindIndex(parameter => parameter.Name == parameterName) - receiverCount;
        if (position < 0)
        {
            return null;
        }

        var named = arguments.OfType<NamedArgument>().FirstOrDefault(argument => argument.Name == parameterName);
        if (named is not null)
        {
            return named.Value.SourceText;
        }

        var positional = arguments.Where(argument => argument is not NamedArgument).ToList();
        return position < positional.Count ? positional[position].SourceText : null;
    }

    // The string argument of the caller-info marker with that attribute name, or null when the parameter has none.
    // A parameter marked `@ConstantExpected` takes only a value known at compile time. Each argument the call passes to
    // such a parameter is folded like an attribute argument; one that does not fold is an error at the argument.
    private static void CheckConstantExpectedArguments(MethodDef definition, CallExpression node,
        List<AstNode> arguments, BodyCompilation context, int receiverCount)
    {
        for (var index = 0; index < arguments.Count; index++)
        {
            var parameterIndex = index + receiverCount;
            if (parameterIndex >= definition.Params.Length)
            {
                break;
            }

            var parameter = definition.Params[parameterIndex];
            if (!parameter.GetCustomAttribs(false).Any(attrib => attrib.Type.Name == "ConstantExpectedAttribute"))
            {
                continue;
            }

            if (!Utils.TryFoldArgument(context.Driver, arguments[index], definition.DeclaringType, out _, out _))
            {
                arguments[index].AddError(
                    $"The argument for '{parameter.Name}' must be a compile-time constant");
            }
        }
    }

    // A literal passed to a parameter marked `@StringSyntax("Regex")` must be a valid pattern. Only literals are checked:
    // a value known at run time is not. The result is a warning, so the call still compiles.
    private static void CheckRegexArguments(MethodDef definition, List<AstNode> arguments, BodyCompilation context,
        int receiverCount)
    {
        for (var index = 0; index < arguments.Count; index++)
        {
            var parameterIndex = index + receiverCount;
            if (parameterIndex >= definition.Params.Length)
            {
                break;
            }

            var parameter = definition.Params[parameterIndex];
            var isRegex = parameter.GetCustomAttribs(false).Any(attrib =>
                attrib.Type.Name == "StringSyntaxAttribute" && attrib.Args.Length > 0 && attrib.Args[0] is "Regex");
            if (!isRegex || arguments[index] is not LiteralNode { Value: string pattern })
            {
                continue;
            }

            try
            {
                _ = new System.Text.RegularExpressions.Regex(pattern);
            }
            catch (ArgumentException ex)
            {
                context.Driver.Messages.Add(Message.Warning(
                    $"The argument for '{parameter.Name}' is not a valid regular expression: {ex.Message}"));
            }
        }
    }

    private static string? CallerMarker(IEnumerable<CustomAttrib> attribs, string attributeName)
    {
        var marker = attribs.FirstOrDefault(attrib => attrib.Type.Name == attributeName);

        return marker is { Args.Length: > 0 } && marker.Args[0] is string value ? value : null;
    }

    // The written name of the argument that the call binds to the parameter with that name, or null when there is none.
    private static string? NameBoundTo(MethodDef definition, string parameterName, List<AstNode> arguments,
        int receiverCount)
    {
        var position = definition.Params.ToList().FindIndex(parameter => parameter.Name == parameterName) - receiverCount;
        if (position < 0)
        {
            return null;
        }

        var named = arguments.OfType<NamedArgument>().FirstOrDefault(argument => argument.Name == parameterName);
        if (named is not null)
        {
            return WrittenNameOf(named);
        }

        var positional = arguments.Where(argument => argument is not NamedArgument).ToList();
        return position < positional.Count ? WrittenNameOf(positional[position]) : null;
    }

    // The written name of an argument for `@CallerArgumentName`: a plain identifier, or the last member of a direct member
    // access such as `order.Total`. Any other expression has no name, so the parameter keeps its default.
    private static string? WrittenNameOf(AstNode argument)
    {
        var value = argument is NamedArgument named ? named.Value : argument;

        return value switch
        {
            Identifier identifier => identifier.Name,
            BinaryOperatorExpression { Operator: "." } access when access.Right is Identifier member => member.Name,
            _ => null
        };
    }

    // Leaves the array as long as the arguments it holds: the slots past the last value are not passed, so the default
    // of their parameter still applies in ConvertArguments.
    private static Value[] TrimTrailingEmpty(Value[] values)
    {
        var last = Array.FindLastIndex(values, value => value is not null);
        return last < 0 ? [] : values[..(last + 1)];
    }

    // A named tuple literal passed to a parameter declared as a named tuple must use that tuple's element names.
    // Checking against the resolved target method's parameter metadata covers both same-compilation functions
    // (including overloads) and imported functions whose parameters carry TupleElementNamesAttribute.
    private static void CheckTupleArgumentNames(MethodDef definition, CallExpression call, int receiverCount)
    {
        var arguments = call.Arguments.ToList();
        for (var index = 0; index < arguments.Count; index++)
        {
            var rawArgument = arguments[index];
            var argument = rawArgument is NamedArgument named ? named.Value : rawArgument;
            if (argument is not TupleLiteral { ElementNames: var literalNames } || literalNames.All(name => name is null))
            {
                continue;
            }

            var targetIndex = rawArgument is NamedArgument namedArg
                ? definition.Params.ToList().FindIndex(parameter => parameter.Name == namedArg.Name)
                : index + receiverCount;
            if (targetIndex < 0 || targetIndex >= definition.Params.Length)
            {
                continue;
            }

            var attribute = definition.Params[targetIndex].GetCustomAttribs(false)
                .FirstOrDefault(data => data.Type.Name == "TupleElementNamesAttribute");
            if (attribute?.Args.FirstOrDefault() is not string[] rawNames || rawNames.Length == 0)
            {
                continue;
            }

            var declaredNames = rawNames.Select(name => string.IsNullOrEmpty(name) ? null : name).ToList();
            if (!literalNames.SequenceEqual(declaredNames))
            {
                argument.AddError(
                    $"Tuple element names ({string.Join(", ", literalNames.Select(n => n ?? "_"))}) do not match " +
                    $"the declared names ({string.Join(", ", declaredNames.Select(n => n ?? "_"))})");
            }
        }
    }

    // The static functions a referenced library brings stand in the `Globals` type of its namespace. Referenced types
    // are not part of the module being built, so they are asked from the resolver.
    private static MethodDesc[] GetReferencedFunctionCandidates(BodyCompilation context, CallExpression node,
        Value[] args)
    {
        var module = context.Driver.Compilation.Module;

        return [.. Utils.ReferencedGlobalsTypes(module, node)
            .SelectMany(type => GetStaticMethodCandidates(node, args, type, context))];
    }

    private bool CreatePrintCalls(BodyCompilation context, CallExpression node, Value[] args)
    {
        if (!PrintAliases.TryGetTarget(node.Callee.Name, out var type, out var target))
        {
            return false;
        }

        // A unit value prints as its number, so the overload is chosen for the raw number. Otherwise the first overload
        // with one parameter, `Write(bool)`, is taken and the unit cannot convert to it.
        var printed = new Value[args.Length];

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];

            printed[index] = argument.ResultType is TypeDef unit && unit.IsUnitType()
                ? context.Builder.CreateFieldLoad(unit.Fields.Single(field => field.Name == "value__"), argument)
                : argument;
        }

        var method = context.Driver.Compilation.Module.Resolver.FindMethod($"{type}::{target}", printed);
        CallInstruction = context.Builder.CreateCall(method,
            Utils.ConvertArguments(method, printed, 0, context));
        return true;
    }

    // The `Globals` types of a module: its own in this compilation, and those of referenced libraries.
    private static IEnumerable<TypeDef> ModuleGlobals(BodyCompilation context, string moduleName)
    {
        var module = context.Driver.Compilation.Module;
        return module.TypeDefs
            .Where(type => type.Name == "Globals" && type.Namespace == moduleName)
            .Concat(Utils.ReferencedGlobalsTypes(module, [moduleName]));
    }

    private static IEnumerable<MethodDesc> ModuleStaticMethods(BodyCompilation context, string moduleName) =>
        ModuleGlobals(context, moduleName).SelectMany(type => type.Methods.Where(m => m.IsStatic));

    // A free function of a module is a static function of the `Globals` type of the module's namespace, so the call
    // looks there for a static function of the callee's name. The module is named by the dotted path on the left.
    private bool CreateModuleFunctionCall(BodyCompilation context, CallExpression node, BinaryOperatorExpression access,
        Value[] args)
    {
        var moduleName = Utils.TypeNameOf(access.Left)?.ToString();
        if (moduleName is null)
        {
            return false;
        }

        var candidates = ModuleGlobals(context, moduleName)
            .SelectMany(type => GetStaticMethodCandidates(node, args, type, context))
            .ToArray();

        if (candidates.Length == 0)
        {
            return false;
        }

        var method = candidates[0];
        CallInstruction = context.Builder.CreateCall(method,
            Utils.ConvertArguments(method, FillCallerArguments(method, node, args, context), 0, context));
        return true;
    }

    private bool CreateStaticExternalCall(BodyCompilation context, CallExpression node, Value[] args)
    {
        // `Type::new(...)` and `Type::Function(...)`: the call happens on the type on the left of `::`.
        if (node.Parent is not BinaryOperatorExpression { Operator: "::" } access || !ReferenceEquals(access.Right, node))
        {
            return false;
        }

        var type = ResolveType(access.Left, context);

        if (type is null && node.Callee.Name == "new" && Utils.TypeNameOf(access.Left) is not GenericTypeName)
        {
            type = Utils.ResolveUnboundGenericType(access.Left, context, expected, args);
        }

        // `module::function(...)`: no type is named on the left, so the left names a module and the function is a free
        // function of that module. A type of the same name wins, so `Type::Function` is unchanged.
        if (type is null && CreateModuleFunctionCall(context, node, access, args))
        {
            return true;
        }

        if (type is null)
        {
            if (!access.Left.Errors.Any())
            {
                var typeName = Utils.TypeNameOf(access.Left);
                if (node.Callee.Name == "new" && typeName is not null && typeName is not GenericTypeName
                    && Utils.FindGenericTypeDefinitions(context.Driver.Compilation.Module, access.Left, typeName).Count > 0)
                {
                    access.AddError($"The type arguments of '{access.Left}' cannot be inferred here; write them explicitly");
                }
                else
                {
                    access.AddError($"'{access.Left}' is not a type");
                }
            }

            return true;
        }

        if (node.Callee.Name == "new")
        {
            var ctor = FindConstructor(type, args);

            if (ctor is null)
            {
                // A value type has a default value even when it declares no parameterless constructor, so `T::new()`
                // is the same zeroed value as `default(T)`, which is what the runtime does for a struct.
                if (args.Length == 0 && type.IsValueType)
                {
                    CallInstruction = context.Builder.CreateDefaultOf(type);
                    return true;
                }

                node.AddError($"No constructor of '{type}' matches the given arguments");
                return true;
            }

            CallInstruction = context.Builder.CreateNewObj(ctor,
                Utils.ConvertArguments(ctor, FillCallerArguments(ctor, node, args, context, 1), 1, context));
            return true;
        }

        if (type is GenericParamType parameter)
        {
            return CreateConstrainedStaticCall(context, node, parameter, args);
        }

        if (type.IsInterface && type is TypeDefOrSpec declaredInterface
            && TypeMethods(declaredInterface).Any(member => member.IsStatic && member.Name == node.Callee.Name))
        {
            node.AddError($"Cannot call static interface member '{node.Callee.Name}' on interface '{type.Name}'; " +
                          "call it through a type parameter constrained to it");
            return true;
        }

        var candidates = GetStaticMethodCandidates(node, args, type, context);

        // No static member of the type: an extension method that takes the type as its receiver is the next place.
        if (candidates.Length == 0)
        {
            var extension = ExtensionStaticCandidates(node, type, args, context);
            if (extension.Length > 0)
            {
                var chosen = PickBest(extension, [.. args.Select(a => a.ResultType)], 0)!;
                CallInstruction = context.Builder.CreateCall(chosen,
                    Utils.ConvertArguments(chosen, FillCallerArguments(chosen, node, args, context), 0, context));
                return true;
            }

            node.AddError($"No matching static function '{node.Callee.Name}' on '{type}'");
            return true;
        }

        // Emitted right away, so the value belongs to the calling method.
        var best = PickBest(candidates, [.. args.Select(a => a.ResultType)], 0)!;

        CallInstruction = context.Builder.CreateCall(best,
            Utils.ConvertArguments(best, FillCallerArguments(best, node, args, context), 0, context));
        return true;
    }

    // `instance.Method(args)` calls the member on the instance, which is passed as the receiver.
    private bool CreateInstanceCall(BodyCompilation context, CallExpression node, Value[] args)
    {
        // The call has to be the right side of the dot: `a.b()` is `.`(a, b()). A call that is itself the left side
        // (`make().GetV()`) is not a member call on that result, and reading it as one recursed forever.
        if (node.Parent is not BinaryOperatorExpression { Operator: "." } access || !ReferenceEquals(access.Right, node))
        {
            return false;
        }

        if (access.Left is SuperExpression)
        {
            return CreateSuperInstanceCall(context, node, access, args);
        }

        var instance = Utils.CreateValue(access.Left, context);

        // A name that could not be read is reported already, so the call is not reported as unknown on top.
        if (instance is Undef && access.Left is Identifier)
        {
            return true;
        }

        // A primitive carries the members of its runtime type, so `value.ToString()` is the `ToString` of `System.Int32`.
        // A generic type is a `TypeSpec`, which is a `TypeDefOrSpec` and carries its instantiated members itself.
        TypeDesc? type;
        if (instance.ResultType is ByrefType byRef)
        {
            type = byRef.ElemType is TypeDefOrSpec byRefType
                ? byRefType
                : Utils.ImportRuntimeType(byRef.ElemType, context);
        }
        else
        {
            type = instance.ResultType is TypeDefOrSpec
                ? instance.ResultType
                : Utils.ImportRuntimeType(instance.ResultType, context);
        }

        if (type is null)
        {
            // An array has no members of its own, so a name on it is reported here instead of as an unknown function.
            if (instance.ResultType is ArrayType or MDArrayType)
            {
                if (CreateExtensionCall(context, node, instance, args))
                {
                    return true;
                }

                node.AddError($"An array has no member '{node.Callee.Name}'");
                return true;
            }

            return false;
        }

        MethodDesc[] candidates = ApplicableCandidates(node, Utils.InstanceMethods(type)
            .Where(m => m.Name == node.Callee.Name && !m.IsStatic && !m.IsConstructor), args, context, 1);

        if (candidates.Length == 0 && CreateExtensionCall(context, node, instance, args))
        {
            return true;
        }

        if (candidates.Length == 0)
        {
            node.AddError($"No matching member '{node.Callee.Name}' on '{type.Name}'");
            return true;
        }

        var target = PickBest(candidates, [.. args.Select(a => a.ResultType)], 1)!;

        if (!Mutability.EnsureMutatingReceiver(access.Left, type, target, context, node))
        {
            return true;
        }

        // A member of a struct receives a managed pointer to the value instead of the value. A variable provides that
        // pointer directly; everything else is a copy, so it is written into a local the call can take the pointer of.
        if (type.IsValueType)
        {
            instance = Utils.StorageOf(access.Left, context) ?? Spill(context, type, instance);
        }

        // A member of an interface has no body, so the call is always dispatched on the runtime type and the IR rejects
        // a direct call to an abstract method. A member of a class or a struct keeps the direct call, unless it is
        // virtual: a call through `obj` has to reach the override, as it does in C#.
        var dispatched = type.IsInterface
            || (!type.IsValueType && target.Attribs.HasFlag(MethodAttributes.Virtual));

        // The receiver counts as the first parameter, so the arguments start after it.
        var converted = Utils.ConvertArguments(target, FillCallerArguments(target, node, args, context, 1), 1, context);

        CallInstruction = dispatched
            ? context.Builder.CreateCallVirt(target, [instance, .. converted])
            : context.Builder.CreateCall(target, [instance, .. converted]);

        return true;
    }

    // `value.Name(args)` without a member of that name calls an extension method: a static method that takes the value
    // as its first argument. A receiver that is a pointer is read first, as the method takes the value itself.
    private bool CreateExtensionCall(BodyCompilation context, CallExpression node, Value instance, Value[] args)
    {
        var receiver = instance.ResultType is ByrefType byRef
            ? context.Builder.CreateLoad(instance, byRef.ElemType, PointerFlags.None)
            : instance;
        Value[] all = [receiver, .. args];

        // An extension is in scope only when its namespace is imported, or when the document declares it. Two extensions
        // that fit the arguments equally well are an error, not a silent choice of the first.
        var inScope = ExtensionMethods.NamedInScope(node.Callee.Name, node);
        var candidates = ApplicableCandidates(node, inScope, all, context, 0);
        if (candidates.Length == 0)
        {
            return false;
        }

        var argumentTypes = all.Select(a => a.ResultType).ToArray();
        var exact = OverloadPicker.ExactMatches(candidates, method => IsExact(method, argumentTypes, 0));
        if (exact.Count > 1)
        {
            node.AddError($"Ambiguous extension method '{node.Callee.Name}': {string.Join(" and ", exact.Select(m => $"{m.DeclaringType.Namespace}.{m.DeclaringType.Name}"))} both fit");
            return true;
        }

        var target = PickBest(candidates, argumentTypes, 0)!;
        var filled = FillCallerArguments(target, node, args, context, 1);
        var converted = Utils.ConvertArguments(target, [receiver, .. filled], 0, context);

        CallInstruction = context.Builder.CreateCall(target, converted);
        return true;
    }

    // `super.Method(args)` looks the member up on the base class and emits a direct call, like C#'s `base.Method()`:
    // the override of the current class is bypassed and the base implementation runs.
    private bool CreateSuperInstanceCall(BodyCompilation context, CallExpression node, BinaryOperatorExpression access,
        Value[] args)
    {
        var baseType = Utils.BaseTypeForSuper(access.Left, context);
        if (baseType is null)
        {
            return true;
        }

        MethodDesc[] candidates = ApplicableCandidates(node, Utils.InstanceMethods(baseType)
            .Where(m => m.Name == node.Callee.Name && !m.IsStatic && !m.IsConstructor), args, context, 1);

        if (candidates.Length == 0)
        {
            node.AddError($"No matching member '{node.Callee.Name}' on base type '{baseType.Name}'");
            return true;
        }

        var target = PickBest(candidates, [.. args.Select(a => a.ResultType)], 1)!;

        if (target.Attribs.HasFlag(MethodAttributes.Abstract))
        {
            node.AddError($"Cannot call abstract member '{node.Callee.Name}' through 'super'");
            return true;
        }

        var converted = Utils.ConvertArguments(target, FillCallerArguments(target, node, args, context, 1), 1, context);
        CallInstruction = context.Builder.CreateCall(target, [context.SelfValue, .. converted]);
        return true;
    }

    // Writes a value into a local of its own type and returns that local, so a member call can take its pointer.
    private static LocalSlot Spill(BodyCompilation context, TypeDesc type, Value value)
    {
        var storage = context.Method.Body!.CreateVar(type, Utils.GenerateIdentifier());

        context.Builder.CreateStore(storage, value);

        return storage;
    }

    // The left side of `::` names a type, either plainly (`Box`), qualified (`Lib.Box`) or generic (`List<string>`).
    private static TypeDesc? ResolveType(AstNode left, BodyCompilation context) =>
        Utils.ResolveTypeName(left, context);

    // A constructor's signature carries the receiver first, so one more parameter than arguments is expected.
    private static MethodDesc? FindConstructor(TypeDesc type, Value[] args)
    {
        MethodDesc[] candidates = [.. type.Methods
            .Where(m => m.IsConstructor)
            .Where(m => Utils.AcceptsArgumentCount(m, args.Length, 1))
            .Where(m => Utils.AcceptsArguments(m, args, 1))];

        return PickBest(candidates, [.. args.Select(a => a.ResultType)], 1);
    }

    // Overload resolution: an overload whose parameters match the arguments exactly wins over one that only accepts them
    // through a conversion. Without that, `writer.Write(value)` would reach `Write(double)` for an `i32` argument,
    // because an `i32` converts to a `double` as well and the first overload of the type would be taken.
    private static MethodDesc? PickBest(MethodDesc[] candidates, TypeDesc[] arguments, int receiverCount) =>
        OverloadPicker.PickExactFirst(candidates, method => IsExact(method, arguments, receiverCount));

    // A candidate whose parameters are the argument types as written, without a conversion between them.
    private static bool IsExact(MethodDesc method, TypeDesc[] arguments, int receiverCount) =>
        NamedArgumentBinder.TryBindPositional(method, arguments.Length, receiverCount, out var binding)
        && ArgumentTypeRules.IsExact(method, binding, arguments, receiverCount);

    private bool CreateConstrainedStaticCall(BodyCompilation context, CallExpression node,
        GenericParamType parameter, Value[] args)
    {
        var raw = ConstraintStaticMethods(parameter, node.Callee.Name).ToArray();
        var candidates = ApplicableCandidates(node, raw, args, context, 0);
        if (candidates.Length == 0)
        {
            if (raw.Length == 0)
            {
                node.AddError($"Type parameter '{parameter.Name}' has no constraint declaring static function " +
                              $"'{node.Callee.Name}'");
            }
            else
            {
                node.AddError($"No matching static function '{node.Callee.Name}' on type parameter '{parameter.Name}'");
            }

            return true;
        }

        var best = PickBest(candidates, [.. args.Select(a => a.ResultType)], 0)!;
        var converted = Utils.ConvertArguments(best, FillCallerArguments(best, node, args, context), 0, context);
        var call = context.Builder.CreateCall(best, converted);
        call.Constraint = parameter;
        CallInstruction = call;
        return true;
    }

    // The static abstract members a type parameter's constraints make available. Inherited interfaces are searched
    // too, and a constraint that is another type parameter contributes its own constraints.
    private static IEnumerable<MethodDesc> ConstraintStaticMethods(GenericParamType parameter, string name)
    {
        var result = new List<MethodDesc>();
        var visitedTypes = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);
        var visitedParameters = new HashSet<GenericParamType>(ReferenceEqualityComparer.Instance);
        CollectConstraintStaticMethods(parameter, name, result, visitedTypes, visitedParameters);
        return result;
    }

    private static void CollectConstraintStaticMethods(GenericParamType parameter, string name,
        List<MethodDesc> result, HashSet<TypeDesc> visitedTypes, HashSet<GenericParamType> visitedParameters)
    {
        if (!visitedParameters.Add(parameter))
        {
            return;
        }

        foreach (var constraint in parameter.Constraints)
        {
            switch (constraint.Sig.Type)
            {
                case GenericParamType other:
                    CollectConstraintStaticMethods(other, name, result, visitedTypes, visitedParameters);
                    break;
                case TypeDefOrSpec contract:
                    CollectInterfaceStaticMethods(contract, name, result, visitedTypes);
                    break;
            }
        }
    }

    private static void CollectInterfaceStaticMethods(TypeDefOrSpec contract, string name, List<MethodDesc> result,
        HashSet<TypeDesc> visitedTypes)
    {
        if (!visitedTypes.Add(contract))
        {
            return;
        }

        foreach (var member in TypeMethods(contract))
        {
            if (member.IsStatic && member.Attribs.HasFlag(MethodAttributes.Abstract) && member.Name == name)
            {
                result.Add(member);
            }
        }

        foreach (var inherited in contract.Interfaces.OfType<TypeDefOrSpec>())
        {
            CollectInterfaceStaticMethods(inherited, name, result, visitedTypes);
        }
    }

    // TypeSpec hides Methods with a covariant property, so reading it through TypeDesc would lose the substitution
    // of the interface's generic arguments.
    private static IReadOnlyList<MethodDesc> TypeMethods(TypeDefOrSpec type) =>
        type is TypeSpec spec ? spec.Methods : type.Definition.Methods;

    private static MethodDesc[] GetStaticMethodCandidates(CallExpression node, IReadOnlyList<Value> args, TypeDesc type,
        BodyCompilation context)
    {
        // A primitive has no member list; its statics can only be extension methods.
        IEnumerable<MethodDesc> members = type is TypeDefOrSpec declared ? TypeMethods(declared) : [];
        members = members.Concat(ExtensionMethods.StaticMembersFor(type, node));

        return ApplicableCandidates(node, members
            .Where(m => m.Name == node.Callee.Name && m.IsStatic), args, context, 0);
    }

    // `Type::Name(value)` for an extension method: the method takes the value as its first argument, so the type on the
    // left names the receiver. Only the extensions of a type that are in scope count.
    private static MethodDesc[] ExtensionStaticCandidates(CallExpression node, TypeDesc type, IReadOnlyList<Value> args,
        BodyCompilation context)
    {
        var inScope = ExtensionMethods.NamedInScope(node.Callee.Name, node)
            .Where(method => method.ParamSig.Count == args.Count
                             && method.ParamSig[0].Type == type);

        return ApplicableCandidates(node, inScope, args, context, 0);
    }

    // The types the call writes as type arguments, resolved in the calling body. Null when one of them does not resolve,
    // so inference is not seeded with a wrong type.
    private static IReadOnlyList<TypeDesc>? WrittenTypeArguments(CallExpression node, BodyCompilation context)
    {
        var containingType = context.Builder.Method.Definition.DeclaringType;
        var resolved = new List<TypeDesc>();

        foreach (var argumentNode in node.TypeArguments)
        {
            var type = Utils.TryGetTypeFromNode(argumentNode, containingType, node, node,
                context.Method.GenericParams);
            if (type is null)
            {
                return null;
            }

            resolved.Add(type);
        }

        return resolved;
    }

    // The count and name of the first type parameter a short explicit type argument list leaves out with no default, or
    // null when the list is complete, or the missing ones all have defaults.
    private static (int Count, string Parameter)? MissingTypeArgumentWithoutDefault(CallExpression node,
        TypeDesc containing)
    {
        if (node.TypeArguments.Count == 0)
        {
            return null;
        }

        foreach (var method in containing.Methods.Where(m => m.Name == node.Callee.Name))
        {
            var parameters = Utils.MethodTypeParameters(method);
            if (parameters.Count <= node.TypeArguments.Count)
            {
                continue;
            }

            for (var index = node.TypeArguments.Count; index < parameters.Count; index++)
            {
                if (!Utils.MethodTypeParameterHasDefault(method, index))
                {
                    return (parameters.Count, parameters[index].Name);
                }
            }
        }

        return null;
    }

    private static MethodDesc[] ApplicableCandidates(CallExpression node, IEnumerable<MethodDesc> methods,
        IReadOnlyList<Value> args, BodyCompilation context, int receiverCount)
    {
        var result = new List<MethodDesc>();

        foreach (var method in methods)
        {
            if (!Utils.AcceptsArgumentCount(method, args.Count, receiverCount))
            {
                continue;
            }

            var genericParameters = Utils.MethodTypeParameters(method);
            MethodDesc? candidate = method;

            if (genericParameters.Count > 0)
            {
                // A complete type argument list is taken as written. A shorter one seeds inference, which binds the
                // parameters it leaves out from the arguments; a default applies only where inference binds nothing.
                candidate = node.TypeArguments.Count == 0 || node.TypeArguments.Count < genericParameters.Count
                    ? SpecializeInferred(node, method, args, context, receiverCount, reportErrors: false,
                        WrittenTypeArguments(node, context))
                    : SpecializeExplicit(node, method, context, reportErrors: false);
            }
            else if (node.TypeArguments.Count > 0)
            {
                candidate = null;
            }

            if (candidate is not null && Utils.AcceptsArguments(candidate, args, receiverCount))
            {
                result.Add(candidate);
            }
        }

        return [.. result];
    }

    private static MethodDesc? SpecializeExplicit(CallExpression node, MethodDesc method, BodyCompilation context,
        bool reportErrors)
    {
        var genericParameters = Utils.MethodTypeParameters(method);
        if (genericParameters.Count == 0 || node.TypeArguments.Count > genericParameters.Count)
        {
            return null;
        }

        var containingType = context.Builder.Method.Definition.DeclaringType;
        var resolved = ImmutableArray.CreateBuilder<TypeDesc>(genericParameters.Count);

        foreach (var argumentNode in node.TypeArguments)
        {
            var type = Utils.TryGetTypeFromNode(argumentNode, containingType, node, node,
                context.Method.GenericParams);
            if (type is null)
            {
                if (reportErrors)
                {
                    node.AddError($"Type argument '{argumentNode}' was not found");
                }

                return null;
            }

            resolved.Add(type);
        }

        // The trailing type parameters the call leaves out take their defaults. Without a default for one of them the
        // call is incomplete, and it is not specialized here.
        for (var index = resolved.Count; index < genericParameters.Count; index++)
        {
            var defaultType = Utils.MethodTypeParameterDefault(method, index, resolved, containingType, node);
            if (defaultType is null)
            {
                if (reportErrors)
                {
                    node.AddError($"Generic function '{method.Name}' needs {genericParameters.Count} type argument(s); " +
                                  $"'{genericParameters[index].Name}' has no default");
                }

                return null;
            }

            resolved.Add(defaultType);
        }

        var arguments = resolved.ToImmutable();

        if (!Utils.MethodTypeArgumentsSatisfyConstraints(method, arguments, containingType.Module,
                reportErrors ? node : null))
        {
            return null;
        }

        try
        {
            return method.GetSpec(arguments);
        }
        catch (InvalidOperationException ex)
        {
            if (reportErrors)
            {
                node.AddError($"Cannot specialize generic function '{method.Name}': {ex.Message}");
            }

            return null;
        }
    }

    private static MethodDesc? SpecializeInferred(CallExpression node, MethodDesc method, IReadOnlyList<Value> args,
        BodyCompilation context, int receiverCount, bool reportErrors, IReadOnlyList<TypeDesc>? given = null)
    {
        var genericParameters = Utils.MethodTypeParameters(method);
        if (genericParameters.Count == 0)
        {
            return method;
        }

        // Type arguments written in the call bind the first parameters. Inference then binds the rest from the arguments.
        var inferred = new Dictionary<int, TypeDesc>();
        for (var index = 0; given is not null && index < given.Count && index < genericParameters.Count; index++)
        {
            inferred[index] = given[index];
        }
        var parameters = method.ParamSig.Skip(receiverCount).ToList();

        for (var i = 0; i < parameters.Count && i < args.Count; i++)
        {
            if (args[i] is Undef || !TryUnify(parameters[i].Type, args[i].ResultType, genericParameters.Count,
                    inferred))
            {
                if (reportErrors)
                {
                    node.AddError($"Cannot infer the type arguments of '{method.Name}'; write them explicitly");
                }

                return null;
            }
        }

        // A type parameter the arguments do not bind takes its default, in declaration order, so a default that names an
        // earlier parameter sees that parameter's inferred type. Inference wins: a bound parameter keeps its type.
        var resolved = ImmutableArray.CreateBuilder<TypeDesc>(genericParameters.Count);
        for (var index = 0; index < genericParameters.Count; index++)
        {
            if (inferred.TryGetValue(index, out var type))
            {
                resolved.Add(type);
                continue;
            }

            var defaultType = Utils.MethodTypeParameterDefault(method, index, resolved,
                context.Builder.Method.Definition.DeclaringType, node);
            if (defaultType is null)
            {
                if (reportErrors)
                {
                    node.AddError($"Cannot infer type parameter '{genericParameters[index].Name}' of " +
                                  $"'{method.Name}'; write the type arguments explicitly");
                }

                return null;
            }

            resolved.Add(defaultType);
        }

        var arguments = resolved.ToImmutable();
        if (!Utils.MethodTypeArgumentsSatisfyConstraints(method, arguments,
                context.Builder.Method.Definition.DeclaringType.Module, reportErrors ? node : null))
        {
            return null;
        }

        try
        {
            return method.GetSpec(arguments);
        }
        catch (InvalidOperationException ex)
        {
            if (reportErrors)
            {
                node.AddError($"Cannot specialize generic function '{method.Name}': {ex.Message}");
            }

            return null;
        }
    }

    private static bool TryUnify(TypeDesc parameterType, TypeDesc argumentType, int methodParameterCount,
        Dictionary<int, TypeDesc> inferred) =>
        GenericInference.TryUnify(parameterType, argumentType, methodParameterCount, inferred);

    protected override bool ShouldListenToChildren(BodyCompilation context, CallExpression node)
    {
        return false;
    }

    // `new(args)` for the expected type: the same constructor and arguments as `Type::new(args)`.
    private static Instruction? BuildExpectedConstructor(BodyCompilation context, CallExpression node, TypeDesc type)
    {
        var args = node.Arguments.Select(argument => Utils.CreateValue(argument, context)).ToArray();
        if (args.Any(argument => argument is Undef))
        {
            return null;
        }

        var ctor = FindConstructor(type, args);
        if (ctor is null)
        {
            if (args.Length == 0 && type.IsValueType)
            {
                return context.Builder.CreateDefaultOf(type) as Instruction;
            }

            node.AddError($"No constructor of '{type}' matches the given arguments");
            return null;
        }

        return context.Builder.CreateNewObj(ctor,
            Utils.ConvertArguments(ctor, FillCallerArguments(ctor, node, args, context, 0), 0, context)) as Instruction;
    }
}
