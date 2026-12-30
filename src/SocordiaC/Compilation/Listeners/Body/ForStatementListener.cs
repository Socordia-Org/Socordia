using System.Reflection;
using SocordiaC.Compilation.Listeners.Body.Lowering;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using Socordia.CodeAnalysis.AST.Expressions;
using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Compilation;
using Socordia.Semantics.Binding;

namespace SocordiaC.Compilation.Listeners.Body;

public class ForStatementListener : Listener<BodyCompilation, AstNode, ForStatement>
{
    protected override void ListenToNode(BodyCompilation context, ForStatement node)
    {
        if (node.VarExpr is not Identifier variable)
        {
            node.AddError("A for loop needs a name for its value, for example `for x in 1..10`");
            return;
        }

        if (node.IsAwait)
        {
            CompileAsyncCollectionLoop(context, node, variable);
            return;
        }

        if (node.Arr is not BinaryOperatorExpression { Operator: ".." or "..<" } range)
        {
            CompileCollectionLoop(context, node, variable);
            return;
        }

        // `a..b` includes the upper bound, `a..<b` stops before it. The step keeps the direction, so a strict
        // comparison is the exclusive test in both directions: `3..<1` counts 3 and 2.
        var inclusive = range.Operator == "..";

        // Everything that can be rejected is checked before the blocks exist, so a rejected loop leaves no half-built
        // control flow graph behind.
        var from = Utils.CreateValue(range.Left, context);
        var to = Utils.CreateValue(range.Right, context);

        if (from.ResultType is not { } fromType || to.ResultType != fromType || !fromType.IsInt())
        {
            node.AddError("A for loop over a range needs integer bounds");
            return;
        }

        if (context.Scope.TryGet<ScopeItem>(variable.Name, out _))
        {
            variable.AddError($"The name '{variable.Name}' is already declared");
            return;
        }

        var body = context.Builder.Method.CreateBlock();
        var cond = context.Builder.Method.CreateBlock();
        var next = context.Builder.Method.CreateBlock();
        var after = context.Builder.Method.CreateBlock();
        cond.SetName("cond");
        body.SetName("body");
        next.SetName("next");
        after.SetName("after");

        var scope = context.Method.Body!;
        var slot = scope.CreateVar(fromType, variable.Name);
        var end = scope.CreateVar(fromType, Utils.GenerateIdentifier());
        var step = scope.CreateVar(fromType, Utils.GenerateIdentifier());

        context.Builder.CreateStore(slot, from);
        context.Builder.CreateStore(end, to);
        context.Builder.CreateStore(step, ConstInt.Create(fromType, 1));

        // The loop variable lives in a scope of its own, so it is not visible after the loop. It is read-only: the body
        // may read it but not assign to it.
        var loopScope = context.Scope.CreateChildScope();
        loopScope.Add(new VariableScopeItem { Slot = slot, Name = variable.Name, IsMutable = false });
        context = context with { Scope = loopScope };

        // `3..1` counts down: the step becomes -1 when the first bound is past the second one. Comparing `x * step` with
        // `end * step` is the same test for both directions, so the loop needs no second body.
        var down = context.Builder.Method.CreateBlock();
        down.SetName("down");
        var ascending = context.Builder.CreateCmp(CompareOp.Sle, context.Builder.CreateLoad(slot),
            context.Builder.CreateLoad(end));

        context.Builder.Block.SetBranch(new BranchInst(ascending, cond, down));

        context.Builder.SetPosition(down);
        context.Builder.CreateStore(step, ConstInt.Create(fromType, -1));
        context.Builder.Block.SetBranch(cond);

        // continue goes through the step, so it does not repeat the same value. break leaves the loop.
        context.Loops.Push(new LoopBranches(next, after, node.Label)
        {
            TryDepth = context.Try.Depth,
            Scope = context.Scope
        });

        context.Builder.SetPosition(body);

        // A loop variable a lambda reads gets a new box in every iteration, holding the current value, so each lambda
        // keeps the value of its own iteration. The counter itself is not boxed.
        var bodyContext = context;
        if (context.CapturedNames.Contains(variable.Name))
        {
            var (box, valueField) = CapturedBoxes.Create(context, fromType, variable.Name);
            var iterationSlot = context.Method.Body!.CreateVar(box, variable.Name);
            context.Builder.CreateStore(iterationSlot, context.Builder.CreateNewObj(box.FindMethod(".ctor")!, []));
            context.Builder.CreateFieldStore(valueField, context.Builder.CreateLoad(iterationSlot),
                context.Builder.CreateLoad(slot));

            // The body gets its own scope, where the iteration's box shadows the counter of the same name.
            var bodyScope = context.Scope.CreateChildScope();
            bodyScope.Add(new VariableScopeItem
            {
                Slot = iterationSlot,
                Name = variable.Name,
                IsMutable = false,
                BoxField = valueField
            });
            bodyContext = context with { Scope = bodyScope };
        }

        BodyCompilation.ListenWithLocation(bodyContext, node.Body);

        if (!BodyCompilation.IsTerminated(context.Builder.Block))
        {
            context.Builder.Block.SetBranch(next);
        }

        context.Builder.SetPosition(next);
        context.Builder.CreateStore(slot,
            context.Builder.CreateAdd(context.Builder.CreateLoad(slot), context.Builder.CreateLoad(step)));
        context.Builder.Block.SetBranch(cond);

        context.Builder.SetPosition(cond);
        var running = context.Builder.CreateCmp(inclusive ? CompareOp.Sle : CompareOp.Slt,
            context.Builder.CreateMul(context.Builder.CreateLoad(slot), context.Builder.CreateLoad(step)),
            context.Builder.CreateMul(context.Builder.CreateLoad(end), context.Builder.CreateLoad(step)));

        cond.SetBranch(new BranchInst(running, body, after));

        context.Builder.SetPosition(after);
        context.Loops.Pop();
    }

    // `for x in collection` walks the collection through its enumerator, as C# `foreach` does. The collection is
    // evaluated once. A struct enumerator is stored in a local, so its methods run on that local and not on a copy.
    // Arrays expose no GetEnumerator of their own, so they go through IEnumerable<T>.
    private static void CompileCollectionLoop(BodyCompilation context, ForStatement node, Identifier variable)
    {
        var collection = Utils.CreateValue(node.Arr, context);
        if (collection is Undef || collection.ResultType is null)
        {
            return;
        }

        var collectionType = collection.ResultType;
        var getEnumerator = FindGetEnumerator(collectionType, context);

        // A type without a GetEnumerator of its own can get one from an extension method, which takes the collection
        // as its argument. The call is static, so the collection is passed by value instead of by its storage.
        var extensionEnumerator = getEnumerator is null ? FindExtensionGetEnumerator(collectionType, node) : null;
        getEnumerator ??= extensionEnumerator;

        if (getEnumerator is null)
        {
            var seen = string.Join(", ", Utils.InstanceMethods(collectionType).Select(m => $"{m.Name}/{m.ParamSig.Count}"));
            node.Arr.AddError($"'{collectionType.Name}' cannot be iterated: it has no GetEnumerator method. Seen: {seen}");
            return;
        }

        var enumeratorType = getEnumerator.ReturnType;
        var moveNext = InterfaceMethod(enumeratorType, "MoveNext");
        var current = InterfaceMethod(enumeratorType, "get_Current");
        if (moveNext is null || current is null)
        {
            node.Arr.AddError($"The enumerator of '{collectionType.Name}' has no MoveNext or Current");
            return;
        }

        var elementType = current.ReturnType;
        // A written type (`for x: i32 in a`) must be the element type, so a wrong one is reported and not silently used.
        if (node.Type is TypeName typeName
            && Utils.TryGetTypeFromNode(typeName, context.Method.Definition.DeclaringType, node) is { } declared
            && declared != elementType)
        {
            node.AddError($"The loop variable is declared as '{declared.Name}' but the elements are '{elementType.Name}'");
            return;
        }

        if (context.Scope.TryGet<ScopeItem>(variable.Name, out _))
        {
            variable.AddError($"The name '{variable.Name}' is already declared");
            return;
        }

        var body = context.Builder.Method.CreateBlock();
        var cond = context.Builder.Method.CreateBlock();
        var after = context.Builder.Method.CreateBlock();
        cond.SetName("cond");
        body.SetName("body");
        after.SetName("after");

        var scope = context.Method.Body!;
        var enumeratorSlot = scope.CreateVar(enumeratorType, Utils.GenerateIdentifier());
        var slot = scope.CreateVar(elementType, variable.Name);

        // The collection is kept in a local, so GetEnumerator runs on storage and not on a copy of the collection.
        var collectionSlot = scope.CreateVar(collectionType, Utils.GenerateIdentifier());
        context.Builder.CreateStore(collectionSlot, collection);
        context.Builder.CreateStore(enumeratorSlot, extensionEnumerator is not null
            ? context.Builder.CreateCall(extensionEnumerator, context.Builder.CreateLoad(collectionSlot))
            : CallOn(context, getEnumerator, collectionSlot));

        // The loop variable lives in a scope of its own, so it is not visible after the loop. It is read-only.
        var loopScope = context.Scope.CreateChildScope();
        loopScope.Add(new VariableScopeItem { Slot = slot, Name = variable.Name, IsMutable = false });
        context = context with { Scope = loopScope };

        // The loop exits when MoveNext reports no more elements. The next step is the condition itself, so continue
        // goes to it and break leaves the loop.
        context.Builder.Block.SetBranch(cond);
        context.Loops.Push(new LoopBranches(cond, after, node.Label)
        {
            TryDepth = context.Try.Depth,
            Scope = context.Scope
        });

        context.Builder.SetPosition(cond);
        var more = CallOn(context, moveNext, enumeratorSlot);
        cond.SetBranch(new BranchInst(more, body, after));

        context.Builder.SetPosition(body);
        context.Builder.CreateStore(slot, CallOn(context, current, enumeratorSlot));

        BodyCompilation.ListenWithLocation(context, node.Body);

        if (!BodyCompilation.IsTerminated(context.Builder.Block))
        {
            context.Builder.Block.SetBranch(cond);
        }

        context.Builder.SetPosition(after);
        context.Loops.Pop();
    }

    // `await for x in sequence` walks an asynchronous sequence through its async enumerator. The source is evaluated
    // once, then the enumerator protocol is built as a synthetic block so its calls are type-checked at the source and
    // not earlier during lowering.
    private static void CompileAsyncCollectionLoop(BodyCompilation context, ForStatement node, Identifier variable)
    {
        // A loop outside an async body already has its diagnostic from LanguageFeatureStage. Leaving it out here avoids
        // reporting the generated awaits a second time.
        if (!RuntimeAsync.IsRuntimeAsync(context.Method))
        {
            return;
        }

        if (node.Arr is BinaryOperatorExpression { Operator: ".." or "..<" })
        {
            node.Arr.AddError("An 'await for' loop needs an asynchronous sequence, not a range");
            return;
        }

        var collection = Utils.CreateValue(node.Arr, context);
        if (collection is Undef || collection.ResultType is null)
        {
            return;
        }

        var collectionType = collection.ResultType;
        var getEnumerator = InterfaceMethod(collectionType, "GetAsyncEnumerator");
        var extensionEnumerator = getEnumerator is null ? FindExtensionGetAsyncEnumerator(collectionType, node) : null;
        getEnumerator ??= extensionEnumerator;

        if (getEnumerator is null)
        {
            node.Arr.AddError($"'{collectionType.Name}' cannot be asynchronously iterated: it has no GetAsyncEnumerator method");
            return;
        }

        var enumeratorType = getEnumerator.ReturnType;
        var moveNext = InterfaceMethod(enumeratorType, "MoveNextAsync");
        var current = InterfaceMethod(enumeratorType, "get_Current");
        if (moveNext is null || current is null)
        {
            node.Arr.AddError($"The async enumerator of '{collectionType.Name}' has no MoveNextAsync or Current");
            return;
        }

        if (!RuntimeAsync.IsAwaitable(moveNext.ReturnType, out var moveResult, out _)
            || moveResult != PrimType.Bool)
        {
            node.Arr.AddError($"The MoveNextAsync of '{collectionType.Name}' must return an awaitable bool");
            return;
        }

        var dispose = InterfaceMethod(enumeratorType, "DisposeAsync");
        if (dispose is not null && !RuntimeAsync.IsAwaitable(dispose.ReturnType, out _, out _))
        {
            node.Arr.AddError($"The DisposeAsync of '{collectionType.Name}' must return an awaitable value");
            return;
        }

        var elementType = current.ReturnType;
        if (node.Type is TypeName typeName
            && Utils.TryGetTypeFromNode(typeName, context.Method.Definition.DeclaringType, node) is { } declared
            && declared != elementType)
        {
            node.AddError($"The loop variable is declared as '{declared.Name}' but the elements are '{elementType.Name}'");
            return;
        }

        if (context.Scope.TryGet<ScopeItem>(variable.Name, out _))
        {
            variable.AddError($"The name '{variable.Name}' is already declared");
            return;
        }

        var sourceName = Utils.GenerateIdentifier();
        var sourceSlot = context.Method.Body!.CreateVar(collectionType, sourceName);
        context.Builder.CreateStore(sourceSlot, collection);

        var loopScope = context.Scope.CreateChildScope();
        loopScope.Add(new VariableScopeItem { Slot = sourceSlot, Name = sourceName, IsMutable = false });

        var lowered = AwaitForLowerer.Lower(node, new Identifier(sourceName), dispose is not null);
        BodyCompilation.ListenWithLocation(context with { Scope = loopScope }, lowered);
    }

    // Calls an instance method on the value held in `receiver`. A struct receiver is passed by its storage, so a method
    // that changes the struct (MoveNext does) changes the stored value. An interface or virtual method is dispatched.
    private static Value CallOn(BodyCompilation context, MethodDesc method, Value slot)
    {
        var receiver = method.DeclaringType.IsValueType ? slot : context.Builder.CreateLoad(slot);
        return method.DeclaringType.IsInterface || method.Attribs.HasFlag(MethodAttributes.Virtual)
            ? context.Builder.CreateCallVirt(method, receiver)
            : context.Builder.CreateCall(method, receiver);
    }

    // An instance method called without arguments, on the type or on an interface it implements. A parameter with a
    // default value may stay out, as the optional cancellation token of IAsyncEnumerable<T>.GetAsyncEnumerator does.
    // Explicit interface implementations are named with the interface in front (`IEnumerable<T>.GetEnumerator`), so
    // the name is matched on its last part.
    private static MethodDesc? InterfaceMethod(TypeDesc type, string name)
    {
        return Utils.InstanceMethods(type)
                   .FirstOrDefault(m => TypeNameSyntax.LastSegment(m.Name) == name && Utils.AcceptsArgumentCount(m, 0, 1))
               ?? type.Interfaces.Select(i => InterfaceMethod(i, name)).FirstOrDefault(m => m is not null);
    }

    // The parameterless GetEnumerator of a collection. An array has none of its own, so it uses IEnumerable<T> of its
    // element type.
    private static MethodDesc? FindGetEnumerator(TypeDesc collectionType, BodyCompilation context)
    {
        if (collectionType is ArrayType array)
        {
            var definition = context.Driver.Compilation.Module.Resolver.Import(typeof(IEnumerable<>));
            var enumerable = definition?.GetSpec([array.ElemType]);
            return enumerable is null ? null : InterfaceMethod(enumerable, "GetEnumerator");
        }

        return InterfaceMethod(collectionType, "GetEnumerator");
    }

    // An extension `GetEnumerator` that takes only the collection, with its type parameters bound from the collection.
    private static MethodDesc? FindExtensionGetEnumerator(TypeDesc collectionType, AstNode node) =>
        ExtensionMethods.NamedInScope("GetEnumerator", node)
            .Where(method => method.ParamSig.Count == 1)
            .Select(method => ExtensionMethods.SpecializeFor(method, collectionType))
            .FirstOrDefault(method => method is not null);

    // An extension GetAsyncEnumerator that needs no argument beyond the collection, with its type parameters bound from
    // the collection.
    private static MethodDesc? FindExtensionGetAsyncEnumerator(TypeDesc collectionType, AstNode node) =>
        ExtensionMethods.NamedInScope("GetAsyncEnumerator", node)
            .Where(method => Utils.AcceptsArgumentCount(method, 0, 1))
            .Select(method => ExtensionMethods.SpecializeFor(method, collectionType))
            .FirstOrDefault(method => method is not null);

    protected override bool ShouldListenToChildren(BodyCompilation context, ForStatement node)
    {
        return false;
    }
}
