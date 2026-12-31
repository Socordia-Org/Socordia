using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using SocordiaC.Stages;
using System.Collections.Immutable;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Iterators;

// Compiles an iterator function into a generated state-machine type and replaces the function body with a stub that
// constructs it. The state machine implements IEnumerable<T>/IEnumerator<T> (or the non-generic interfaces) with a
// state field, a Current field, MoveNext, Dispose, Reset and GetEnumerator. Parameters and locals that live across a
// yield are lifted into fields, and each yield suspends MoveNext by returning true and resumes at its own block.
public static class IteratorGenerator
{
    private static int _counter;

    private static int NextIndex() => Interlocked.Increment(ref _counter);

    public static void Generate(Driver context, FunctionDefinition node, MethodDef def, IteratorInfo info)
    {
        var declaring = def.Definition.DeclaringType;
        var module = declaring.Module;
        var resolver = module.Resolver;

        var originalTypeParams = declaring.GenericParams;
        var originalMethodParams = def.GenericParams
            .Where(parameter => parameter.IsMethodParam)
            .OrderBy(parameter => parameter.Index)
            .ToArray();
        var originalGenericParams = originalTypeParams.Concat(originalMethodParams).ToArray();
        var isGeneric = originalGenericParams.Length > 0;

        var stateMachineGenericParams = new List<GenericParamType>();
        for (var index = 0; index < originalTypeParams.Length; index++)
        {
            var parameter = originalTypeParams[index];
            stateMachineGenericParams.Add(new GenericParamType(index, false, parameter.Name, parameter.Attribs,
                ImmutableArray<GenericParamConstraint>.Empty));
        }

        for (var index = 0; index < originalMethodParams.Length; index++)
        {
            var parameter = originalMethodParams[index];
            stateMachineGenericParams.Add(new GenericParamType(originalTypeParams.Length + index, false,
                parameter.Name, parameter.Attribs, ImmutableArray<GenericParamConstraint>.Empty));
        }

        var genericMap = new Dictionary<(bool IsMethodParam, int Index), GenericParamType>();
        for (var index = 0; index < originalTypeParams.Length; index++)
        {
            genericMap[(false, originalTypeParams[index].Index)] = stateMachineGenericParams[index];
        }

        for (var index = 0; index < originalMethodParams.Length; index++)
        {
            genericMap[(true, originalMethodParams[index].Index)] =
                stateMachineGenericParams[originalTypeParams.Length + index];
        }

        for (var index = 0; index < originalTypeParams.Length; index++)
        {
            CopyConstraints(originalTypeParams[index], stateMachineGenericParams[index], genericMap);
        }

        for (var index = 0; index < originalMethodParams.Length; index++)
        {
            CopyConstraints(originalMethodParams[index], stateMachineGenericParams[originalTypeParams.Length + index],
                genericMap);
        }

        var stateMachine = module.CreateType(declaring.Namespace, $"<iterator>{NextIndex()}",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, resolver.SysTypes.Object,
            isGeneric ? [.. stateMachineGenericParams] : null!);
        stateMachine.AddCompilerGeneratedAttribute(context.Compilation);
        Mappings.SynthesizedOrigins[stateMachine] = def;

        var stateMachineSelf = stateMachine.SelfType();
        GenericContext? stateMachineContext = isGeneric
            ? new GenericContext(stateMachineGenericParams.Cast<TypeDesc>().ToArray(), [])
            : null;
        FieldDesc FieldToken(FieldDef field) =>
            stateMachineContext is { } genericContext ? field.GetSpec(genericContext) : field;
        MethodDesc MethodToken(MethodDef method) =>
            stateMachineContext is { } genericContext ? method.GetSpec(genericContext) : method;

        var element = Substitute(info.ElementType, genericMap);
        TypeSpec? genericEnumerableSpec = null;
        TypeSpec? genericEnumeratorSpec = null;
        TypeSpec? asyncEnumerableSpec = null;
        TypeSpec? asyncEnumeratorSpec = null;
        TypeDefOrSpec nonGenericEnumerable = (TypeDefOrSpec)resolver.Import(typeof(System.Collections.IEnumerable));
        TypeDefOrSpec nonGenericEnumerator = (TypeDefOrSpec)resolver.Import(typeof(System.Collections.IEnumerator));

        if (info.IsGeneric)
        {
            genericEnumerableSpec = ((TypeDefOrSpec)resolver.Import(typeof(IEnumerable<>)))
                .GetSpec(ImmutableArray.Create<TypeDesc>(element));
            genericEnumeratorSpec = ((TypeDefOrSpec)resolver.Import(typeof(IEnumerator<>)))
                .GetSpec(ImmutableArray.Create<TypeDesc>(element));
        }

        if (info.IsAsync)
        {
            asyncEnumeratorSpec =
                ((TypeDefOrSpec)resolver.Import(typeof(System.Collections.Generic.IAsyncEnumerator<>)))
                .GetSpec(ImmutableArray.Create<TypeDesc>(element));
            stateMachine.Interfaces.Add(asyncEnumeratorSpec);
            stateMachine.Interfaces.Add((TypeDefOrSpec)resolver.Import(typeof(System.IAsyncDisposable)));
            if (!info.IsEnumerator)
            {
                asyncEnumerableSpec =
                    ((TypeDefOrSpec)resolver.Import(typeof(System.Collections.Generic.IAsyncEnumerable<>)))
                    .GetSpec(ImmutableArray.Create<TypeDesc>(element));
                stateMachine.Interfaces.Add(asyncEnumerableSpec);
            }
        }
        else if (info.IsGeneric)
        {
            if (!info.IsEnumerator)
            {
                stateMachine.Interfaces.Add(genericEnumerableSpec!);
                stateMachine.Interfaces.Add(nonGenericEnumerable);
            }

            stateMachine.Interfaces.Add(genericEnumeratorSpec!);
            stateMachine.Interfaces.Add(nonGenericEnumerator);
        }
        else
        {
            if (!info.IsEnumerator)
            {
                stateMachine.Interfaces.Add(nonGenericEnumerable);
            }

            stateMachine.Interfaces.Add(nonGenericEnumerator);
        }

        var stateField = FieldToken(stateMachine.CreateField("state", new TypeSig(PrimType.Int32), FieldAttributes.Private));
        var currentField = FieldToken(stateMachine.CreateField("current", new TypeSig(element), FieldAttributes.Private));
        var suspendingField = FieldToken(stateMachine.CreateField("suspending", new TypeSig(PrimType.Int32),
            FieldAttributes.Private));
        var disposingField = FieldToken(stateMachine.CreateField("disposing", new TypeSig(PrimType.Int32),
            FieldAttributes.Private));

        var receiverArgument = def.IsStatic ? null : def.Body!.Args[0];
        var receiverType = receiverArgument?.ResultType is ByrefType receiverByref
            ? receiverByref.ElemType
            : receiverArgument?.ResultType;
        receiverType = receiverType is null ? null : Substitute(receiverType, genericMap);
        var receiverField = receiverType is null
            ? null
            : FieldToken(stateMachine.CreateField("__self", new TypeSig(receiverType), FieldAttributes.Private));

        var astParameters = node.Signature.Parameters.ToList();
        var cancellationParamIndex = astParameters.FindIndex(
            parameter => parameter.Attributes.Any(attribute => attribute.Is("EnumeratorCancellation")));
        var paramFields = new List<FieldDesc>();
        var paramTypes = new List<TypeDesc>();
        var argOffset = def.IsStatic ? 0 : 1;
        for (var index = 0; index < astParameters.Count; index++)
        {
            var type = Substitute(def.Body!.Args[argOffset + index].ResultType, genericMap);
            paramTypes.Add(type);
            paramFields.Add(FieldToken(stateMachine.CreateField($"__p{index}", new TypeSig(type), FieldAttributes.Private)));
        }

        // Constructor: calls object's constructor and stores the iterator arguments in fields.
        var ctorParameters = new List<ParamDef> { new(new TypeSig(stateMachineSelf), "this") };
        if (receiverField is not null)
        {
            ctorParameters.Add(new ParamDef(new TypeSig(receiverType!), "__self"));
        }

        for (var index = 0; index < astParameters.Count; index++)
        {
            ctorParameters.Add(new ParamDef(new TypeSig(paramTypes[index]), astParameters[index].Name));
        }

        var ctor = stateMachine.CreateMethod(".ctor", new TypeSig(PrimType.Void), [.. ctorParameters],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        ctor.Body = new MethodBody(ctor);
        {
            var builder = new IRBuilder(ctor.Body.CreateBlock());
            builder.CreateCall(resolver.SysTypes.Object.FindMethod(".ctor")!, ctor.Body.Args[0]);
            builder.CreateFieldStore(stateField, ctor.Body.Args[0], ConstInt.CreateI(0));
            if (receiverField is not null)
            {
                builder.CreateFieldStore(receiverField, ctor.Body.Args[0], ctor.Body.Args[1]);
            }

            var paramOffset = receiverField is null ? 1 : 2;
            for (var index = 0; index < paramFields.Count; index++)
            {
                builder.CreateFieldStore(paramFields[index], ctor.Body.Args[0],
                    ctor.Body.Args[index + paramOffset]);
            }

            builder.CreateReturn();
            ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);
        }

        var ctorForStateMachine = MethodToken(ctor);
        var thisParam = new ParamDef(new TypeSig(stateMachineSelf), "this");

        // MoveNext: the dispatcher in the entry block picks the block for the current state, and the body continues
        // from there until the next yield, a yield break or the end. For async iterators this is MoveNextCore, a
        // runtime-async method returning ValueTask<bool>; MoveNextAsync wraps it.
        var moveNextReturn = info.IsAsync
            ? (TypeDesc)((TypeDefOrSpec)resolver.Import(typeof(System.Threading.Tasks.ValueTask<>)))
                .GetSpec(ImmutableArray.Create<TypeDesc>(PrimType.Bool))
            : PrimType.Bool;
        var moveNext = stateMachine.CreateMethod(info.IsAsync ? "MoveNextCore" : "MoveNext",
            new TypeSig(moveNextReturn), [thisParam],
            info.IsAsync
                ? MethodAttributes.Private | MethodAttributes.HideBySig
                : MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final
                    | MethodAttributes.HideBySig | MethodAttributes.NewSlot);
        if (info.IsAsync)
        {
            moveNext.ImplAttribs |= RuntimeAsync.AsyncMethodImpl;
        }
        moveNext.Body = new MethodBody(moveNext);
        {
            var entry = moveNext.Body.CreateBlock();
            var start = moveNext.Body.CreateBlock();
            start.SetName("start");
            var builder = new IRBuilder(start);
            var moveNextThis = moveNext.Body.Args[0];
            var entryBuilder = new IRBuilder(entry);

            Value? selfValue = null;
            LocalSlot? selfSlot = null;
            if (receiverField is not null)
            {
                if (receiverArgument!.ResultType is ByrefType)
                {
                    if (info.IsAsync)
                    {
                        // A byref to a state machine field does not survive a runtime-async suspension. Keep the
                        // struct receiver in an ordinary local, reloaded on entry and spilled back at every yield.
                        selfSlot = moveNext.Body.CreateVar(receiverType!, "__self");
                        selfValue = selfSlot;
                    }
                    else
                    {
                        var address = new FieldAddrInst(receiverField, moveNextThis, false);
                        entry.InsertFirst(address);
                        selfValue = address;
                    }
                }
                else
                {
                    selfValue = entryBuilder.CreateFieldLoad(receiverField, moveNextThis);
                }
            }

            var (sourceName, sourceText) = DebugLocations.SourceOf(context, node);

            var scope = ((Scope)node.Root.Tag!).CreateChildScope();

            var paramSlots = new Dictionary<LocalSlot, FieldDesc>();
            var liftedFields = new Dictionary<LocalSlot, FieldDesc>();
            var localIndex = 0;
            FieldDesc FieldFor(LocalSlot slot)
            {
                if (paramSlots.TryGetValue(slot, out var paramField))
                {
                    return paramField;
                }

                if (!liftedFields.TryGetValue(slot, out var field))
                {
                    field = FieldToken(stateMachine.CreateField($"__local{localIndex++}", new TypeSig(slot.Type),
                        FieldAttributes.Private));
                    liftedFields[slot] = field;
                }

                return field;
            }

            if (selfSlot is not null)
            {
                paramSlots[selfSlot] = receiverField!;
            }

            for (var index = 0; index < astParameters.Count; index++)
            {
                var astParameter = astParameters[index];
                var slot = moveNext.Body.CreateVar(paramTypes[index], astParameter.Name);
                paramSlots[slot] = paramFields[index];
                scope.Add(new VariableScopeItem
                {
                    Name = astParameter.Name,
                    Slot = slot,
                    IsMutable = true,
                    Tags = TagChecks.TagsOf(astParameter.Type, paramTypes[index], declaring)
                });
                if (!info.IsAsync)
                {
                    // The parameter is passed to the stub, which stores it in the field. Reading it back into a slot
                    // makes it an ordinary local; lifting then points the slot at the same field again.
                    builder.CreateStore(slot, builder.CreateFieldLoad(paramFields[index], moveNextThis));
                }
            }

            TypeDesc fieldOwner = declaring.GenericParams.Length > 0
                ? declaring.GetSpec(ImmutableArray.CreateRange(
                    declaring.GenericParams.Select(parameter => Substitute(parameter, genericMap))))
                : declaring;
            foreach (var field in Utils.InstanceFieldsOf(fieldOwner))
            {
                if (field.IsStatic || receiverField is not null)
                {
                    scope.Add(new FieldScopeItem { Name = field.Name, Field = field });
                }
            }

            var iterator = new IteratorContext
            {
                StateField = stateField,
                CurrentField = currentField,
                SuspendingField = suspendingField,
                DisposingField = disposingField,
                MoveNextThis = moveNextThis,
                ElementType = element,
                SpillLocals = info.IsAsync
                    ? spillBuilder =>
                    {
                        foreach (var slot in moveNext.Body.LocalVars().ToList())
                        {
                            spillBuilder.CreateFieldStore(FieldFor(slot), moveNextThis, spillBuilder.CreateLoad(slot));
                        }
                    }
                    : null
            };

            var bodyScope = scope.CreateChildScope();
            bodyScope.IsBlockScope = true;
            var bodyCompilation = new BodyCompilation(context, moveNext, builder, bodyScope)
            {
                SourceName = sourceName,
                SourceText = sourceText,
                IsExpressionBody = false,
                CapturedNames = LambdaCaptures.NamesReadByLambdas(node.Body!, context.TreeCallees),
                RootScope = scope,
                Iterator = iterator,
                MemberOwner = (TypeDefOrSpec)fieldOwner,
                MemberNode = node,
                HasReceiver = !def.IsStatic,
                ReceiverOverride = selfValue
            };

            foreach (var statement in node.Body!.Children.ToList())
            {
                BodyCompilation.ListenWithLocation(bodyCompilation, statement);
            }

            if (!BodyCompilation.IsTerminated(builder.Block))
            {
                ScopeCleanup.EmitScope(bodyCompilation, bodyScope);
            }

            if (!BodyCompilation.IsTerminated(builder.Block))
            {
                builder.CreateFieldStore(stateField, moveNextThis, ConstInt.CreateI(-1));
                builder.Emit(new ReturnInst(ConstInt.CreateI(0)));
            }

            var finish = moveNext.Body.CreateBlock();
            finish.SetName("finish");
            var finishBuilder = new IRBuilder(finish);
            finishBuilder.CreateFieldStore(stateField, moveNextThis, ConstInt.CreateI(-1));
            finishBuilder.CreateReturn(ConstInt.CreateI(0));

            if (info.IsAsync)
            {
                // Locals stay ordinary IL locals, so the runtime-async implementation preserves them across `await`
                // without keeping a managed byref to a state machine field alive over a suspension. They are reloaded
                // from their fields here, before the dispatcher, and spilled again at every yield.
                foreach (var slot in moveNext.Body.LocalVars().ToList())
                {
                    entryBuilder.CreateStore(slot, entryBuilder.CreateFieldLoad(FieldFor(slot), moveNextThis));
                }
            }
            else
            {
                // Lift every local of MoveNext into a field of the state machine, so it survives a suspension. Parameters
                // keep the field the stub already stored them in.
                foreach (var slot in moveNext.Body.LocalVars().ToList())
                {
                    var field = FieldFor(slot);
                    var address = new FieldAddrInst(field, moveNextThis, false);
                    entry.InsertFirst(address);
                    slot.ReplaceUses(address);
                    slot.Remove();
                }
            }

            // State 0 starts the body, state k (1..n) resumes after the k-th yield.
            var targets = new List<BasicBlock> { start };
            targets.AddRange(iterator.EntryTargets());
            var stateLoad = entryBuilder.CreateFieldLoad(stateField, moveNextThis);
            var sw = new SwitchInst(stateLoad, finish, [.. targets]);
            entry.SetBranch(sw);

            var sequencePoints = DebugLocations.SequencePointsFor(context, moveNext, sourceName, sourceText);
            if (info.IsAsync)
            {
                // The runtime-async ABI exposes ValueTask<bool> in metadata but takes and returns bool in IL.
                var declaredReturn = moveNext.ReturnParam.Sig;
                moveNext.ReturnParam.Sig = new TypeSig(PrimType.Bool);
                try
                {
                    moveNext.ILBody = ILGenerator.GenerateCode(moveNext.Body, sequencePoints);
                }
                finally
                {
                    moveNext.ReturnParam.Sig = declaredReturn;
                }
            }
            else
            {
                moveNext.ILBody = ILGenerator.GenerateCode(moveNext.Body, sequencePoints);
            }

            sequencePoints?.BuildAndReplace();
            if (sequencePoints is not null)
                DebugLocations.AttachLocalScopes(moveNext);
        }

        if (info.IsAsync)
        {
            var valueTaskOfBool = ((TypeDefOrSpec)resolver.Import(typeof(System.Threading.Tasks.ValueTask<>)))
                .GetSpec(ImmutableArray.Create<TypeDesc>(PrimType.Bool));
            var moveNextAsync = stateMachine.CreateMethod("MoveNextAsync", new TypeSig(valueTaskOfBool), [thisParam],
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
                | MethodAttributes.NewSlot);
            moveNextAsync.Body = new MethodBody(moveNextAsync);
            {
                var builder = new IRBuilder(moveNextAsync.Body.CreateBlock());
                Value result = builder.CreateCall(MethodToken(moveNext), moveNextAsync.Body.Args[0]);
                if (result is Instruction { Block: null } instruction)
                {
                    result = builder.Emit(instruction);
                }

                builder.CreateReturn(result);
                moveNextAsync.ILBody = ILGenerator.GenerateCode(moveNextAsync.Body);
            }
        }

        // Current property.
        var getCurrent = stateMachine.CreateMethod("get_Current", new TypeSig(element), [thisParam],
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
            | MethodAttributes.NewSlot | MethodAttributes.SpecialName);
        getCurrent.Body = new MethodBody(getCurrent);
        {
            var builder = new IRBuilder(getCurrent.Body.CreateBlock());
            builder.CreateReturn(builder.CreateFieldLoad(currentField, getCurrent.Body.Args[0]));
            getCurrent.ILBody = ILGenerator.GenerateCode(getCurrent.Body);
        }

        if (!info.IsAsync)
        {
            // Explicit non-generic get_Current, boxing the element when it is a value type.
            var nonGenericGetCurrent = stateMachine.CreateMethod("System.Collections.IEnumerator.get_Current",
                new TypeSig(PrimType.Object), [thisParam],
                MethodAttributes.Private | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
                | MethodAttributes.NewSlot | MethodAttributes.SpecialName);
            nonGenericGetCurrent.Body = new MethodBody(nonGenericGetCurrent);
            {
                var builder = new IRBuilder(nonGenericGetCurrent.Body.CreateBlock());
                Value current = builder.CreateFieldLoad(currentField, nonGenericGetCurrent.Body.Args[0]);
                if (IsValueType(element))
                {
                    current = builder.CreateBox(element, current);
                }

                builder.CreateReturn(current);
                nonGenericGetCurrent.ILBody = ILGenerator.GenerateCode(nonGenericGetCurrent.Body);
            }

            stateMachine.MethodImpls[nonGenericEnumerator.FindMethod("get_Current")!] = nonGenericGetCurrent;
        }

        if (info.IsAsync)
        {
            var valueTask = (TypeDefOrSpec)resolver.Import(typeof(System.Threading.Tasks.ValueTask));
            var disposeAsync = stateMachine.CreateMethod("DisposeAsync", new TypeSig(valueTask), [thisParam],
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
                | MethodAttributes.NewSlot);
            disposeAsync.Body = new MethodBody(disposeAsync);
            {
                var body = disposeAsync.Body;
                var thisArg = body.Args[0];
                var entry = body.CreateBlock();
                var builder = new IRBuilder(entry);
                var runBlock = body.CreateBlock();
                runBlock.SetName("dispose_run");
                var doneBlock = body.CreateBlock();
                doneBlock.SetName("dispose_done");

                var stateLoad = builder.CreateFieldLoad(stateField, thisArg);
                var running = builder.CreateSgt(stateLoad, ConstInt.CreateI(0));
                builder.Emit(new BranchInst(running, runBlock, doneBlock));

                var runBuilder = new IRBuilder(runBlock);
                runBuilder.CreateFieldStore(disposingField, thisArg, ConstInt.CreateI(1));
                Value callResult = runBuilder.CreateCall(MethodToken(moveNext), thisArg);
                if (callResult is Instruction { Block: null } callInstruction)
                {
                    runBuilder.Emit(callInstruction);
                }

                runBuilder.CreateFieldStore(disposingField, thisArg, ConstInt.CreateI(0));
                runBlock.SetBranch(doneBlock);

                var doneBuilder = new IRBuilder(doneBlock);
                doneBuilder.CreateFieldStore(stateField, thisArg, ConstInt.CreateI(-1));
                Value completed = doneBuilder.CreateDefaultOf(valueTask);
                if (completed is Instruction { Block: null } instruction)
                {
                    completed = doneBuilder.Emit(instruction);
                }

                doneBuilder.CreateReturn(completed);
                disposeAsync.ILBody = ILGenerator.GenerateCode(disposeAsync.Body);
            }
        }
        else
        {
            var dispose = stateMachine.CreateMethod("Dispose", new TypeSig(PrimType.Void), [thisParam],
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
                | MethodAttributes.NewSlot);
            dispose.Body = new MethodBody(dispose);
            {
                var body = dispose.Body;
                var thisArg = body.Args[0];
                var entry = body.CreateBlock();
                var builder = new IRBuilder(entry);
                var runBlock = body.CreateBlock();
                runBlock.SetName("dispose_run");
                var doneBlock = body.CreateBlock();
                doneBlock.SetName("dispose_done");

                var stateLoad = builder.CreateFieldLoad(stateField, thisArg);
                var running = builder.CreateSgt(stateLoad, ConstInt.CreateI(0));
                builder.Emit(new BranchInst(running, runBlock, doneBlock));

                var runBuilder = new IRBuilder(runBlock);
                runBuilder.CreateFieldStore(disposingField, thisArg, ConstInt.CreateI(1));
                Value callResult = runBuilder.CreateCall(MethodToken(moveNext), thisArg);
                if (callResult is Instruction { Block: null } callInstruction)
                {
                    runBuilder.Emit(callInstruction);
                }

                runBuilder.CreateFieldStore(disposingField, thisArg, ConstInt.CreateI(0));
                runBlock.SetBranch(doneBlock);

                var doneBuilder = new IRBuilder(doneBlock);
                doneBuilder.CreateFieldStore(stateField, thisArg, ConstInt.CreateI(-1));
                doneBuilder.CreateReturn();
                dispose.ILBody = ILGenerator.GenerateCode(dispose.Body);
            }

            var reset = stateMachine.CreateMethod("Reset", new TypeSig(PrimType.Void), [thisParam],
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
                | MethodAttributes.NewSlot);
            reset.Body = new MethodBody(reset);
            {
                var builder = new IRBuilder(reset.Body.CreateBlock());
                builder.CreateReturn();
                reset.ILBody = ILGenerator.GenerateCode(reset.Body);
            }
        }

        Value CreateEnumerator(IRBuilder builder, Value thisArg)
        {
            var arguments = new List<Value>();
            if (receiverField is not null)
            {
                arguments.Add(builder.CreateFieldLoad(receiverField, thisArg));
            }

            arguments.AddRange(paramFields
                .Select(field => builder.CreateFieldLoad(field, thisArg)));
            Value instance = builder.CreateNewObj(ctorForStateMachine, [.. arguments]);
            if (instance is Instruction { Block: null } instruction)
            {
                instance = builder.Emit(instruction);
            }

            return instance;
        }

        if (info.IsAsync)
        {
            if (!info.IsEnumerator)
            {
                var tokenType = (TypeDefOrSpec)resolver.Import(typeof(System.Threading.CancellationToken));
                var tokenParameter = new ParamDef(new TypeSig(tokenType), "cancellationToken");
                var getAsyncEnumerator = stateMachine.CreateMethod("GetAsyncEnumerator",
                    new TypeSig(asyncEnumeratorSpec!), [thisParam, tokenParameter],
                    MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final
                    | MethodAttributes.HideBySig | MethodAttributes.NewSlot);
                getAsyncEnumerator.Body = new MethodBody(getAsyncEnumerator);
                {
                    var entry = getAsyncEnumerator.Body.CreateBlock();
                    var builder = new IRBuilder(entry);
                    var thisArg = getAsyncEnumerator.Body.Args[0];
                    if (cancellationParamIndex >= 0)
                    {
                        // A token passed by the consumer through WithCancellation replaces the parameter value
                        // unless it is the default token.
                        var token = getAsyncEnumerator.Body.Args[1];
                        Value defaultToken = builder.CreateDefaultOf(tokenType);
                        if (defaultToken is Instruction { Block: null } defaultInstruction)
                        {
                            defaultToken = builder.Emit(defaultInstruction);
                        }

                        var comparer = tokenType.FindMethod("op_Inequality")!;
                        Value unequal = builder.CreateCall(comparer, token, defaultToken);
                        if (unequal is Instruction { Block: null } unequalInstruction)
                        {
                            unequal = builder.Emit(unequalInstruction);
                        }

                        var overrideBlock = getAsyncEnumerator.Body.CreateBlock();
                        var createBlock = getAsyncEnumerator.Body.CreateBlock();
                        entry.SetBranch(new BranchInst(unequal, overrideBlock, createBlock));

                        var overrideBuilder = new IRBuilder(overrideBlock);
                        overrideBuilder.CreateFieldStore(paramFields[cancellationParamIndex], thisArg, token);
                        overrideBlock.SetBranch(new BranchInst(createBlock));

                        var createBuilder = new IRBuilder(createBlock);
                        createBuilder.CreateReturn(CreateEnumerator(createBuilder, thisArg));
                    }
                    else
                    {
                        builder.CreateReturn(CreateEnumerator(builder, thisArg));
                    }

                    getAsyncEnumerator.ILBody = ILGenerator.GenerateCode(getAsyncEnumerator.Body);
                }
            }
        }
        else if (!info.IsEnumerator)
        {
            var getEnumeratorReturn = info.IsGeneric ? (TypeDesc)genericEnumeratorSpec! : nonGenericEnumerator;
            var getEnumerator = stateMachine.CreateMethod("GetEnumerator", new TypeSig(getEnumeratorReturn),
                [thisParam],
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
                | MethodAttributes.NewSlot);
            getEnumerator.Body = new MethodBody(getEnumerator);
            {
                var builder = new IRBuilder(getEnumerator.Body.CreateBlock());
                builder.CreateReturn(CreateEnumerator(builder, getEnumerator.Body.Args[0]));
                getEnumerator.ILBody = ILGenerator.GenerateCode(getEnumerator.Body);
            }

            if (info.IsGeneric)
            {
                var explicitGetEnumerator = stateMachine.CreateMethod("System.Collections.IEnumerable.GetEnumerator",
                    new TypeSig(nonGenericEnumerable.FindMethod("GetEnumerator")!.ReturnType), [thisParam],
                    MethodAttributes.Private | MethodAttributes.Virtual | MethodAttributes.Final
                    | MethodAttributes.HideBySig | MethodAttributes.NewSlot);
                explicitGetEnumerator.Body = new MethodBody(explicitGetEnumerator);
                {
                    var builder = new IRBuilder(explicitGetEnumerator.Body.CreateBlock());
                    builder.CreateReturn(CreateEnumerator(builder, explicitGetEnumerator.Body.Args[0]));
                    explicitGetEnumerator.ILBody = ILGenerator.GenerateCode(explicitGetEnumerator.Body);
                }

                stateMachine.MethodImpls[nonGenericEnumerable.FindMethod("GetEnumerator")!] = explicitGetEnumerator;
            }
        }

        // Replace the original function with a stub that creates the state machine; the state machine does not hold a
        // reference to it, and the body only starts running when MoveNext is first called.
        var stubBuilder = new IRBuilder(def.Body!.CreateBlock());
        var stubScope = ((Scope)node.Root.Tag!).CreateChildScope();
        var (stubSourceName, stubSourceText) = DebugLocations.SourceOf(context, node);
        var stubCompilation = new BodyCompilation(context, def, stubBuilder, stubScope)
        {
            SourceName = stubSourceName,
            SourceText = stubSourceText,
            RootScope = stubScope
        };

        CompileFunctionsStage.EmitParameterNullChecks(stubBuilder, node, context);
        CompileFunctionsStage.EmitParameterTagChecks(stubCompilation, node, astParameters, firstParameter: 0);

        var stubArgs = new List<Value>();
        if (receiverField is not null)
        {
            var receiver = def.Body.Args[0];
            stubArgs.Add(receiver.ResultType is ByrefType byref
                ? stubBuilder.CreateLoad(receiver, byref.ElemType, PointerFlags.None)
                : receiver);
        }

        // The receiver already sits first in the original arguments, so the iterator parameters start after it.
        stubArgs.AddRange(def.Body.Args.Skip(receiverField is null ? 0 : 1));

        MethodDesc stubCtor = isGeneric
            ? ctor.GetSpec(new GenericContext(originalGenericParams.Cast<TypeDesc>().ToArray(), []))
            : ctor;
        Value newInstance = stubBuilder.CreateNewObj(stubCtor, [.. stubArgs]);
        if (newInstance is Instruction { Block: null } newInstanceInstruction)
        {
            newInstance = stubBuilder.Emit(newInstanceInstruction);
        }

        stubBuilder.CreateReturn(newInstance);

        var stubPoints = DebugLocations.SequencePointsFor(context, def, stubSourceName, stubSourceText);
        def.ILBody = ILGenerator.GenerateCode(def.Body, stubPoints);
        stubPoints?.BuildAndReplace();
    }

    private static bool IsValueType(TypeDesc type) => type switch
    {
        PrimType => true,
        GenericParamType => true,
        TypeDefOrSpec { IsValueType: true } => true,
        _ => false
    };

    private static void CopyConstraints(GenericParamType source, GenericParamType target,
        Dictionary<(bool IsMethodParam, int Index), GenericParamType> genericMap)
    {
        if (source.Constraints.IsDefaultOrEmpty)
        {
            return;
        }

        var constraints = ImmutableArray.CreateBuilder<GenericParamConstraint>(source.Constraints.Length);
        foreach (var constraint in source.Constraints)
        {
            constraints.Add(new GenericParamConstraint(
                new TypeSig(Substitute(constraint.Sig.Type, genericMap), constraint.Sig.Modifiers),
                constraint.CustomAttribs));
        }

        target.Constraints = constraints.ToImmutable();
    }

    private static TypeDesc Substitute(TypeDesc type,
        Dictionary<(bool IsMethodParam, int Index), GenericParamType> genericMap)
    {
        if (type is GenericParamType parameter
            && genericMap.TryGetValue((parameter.IsMethodParam, parameter.Index), out var mapped))
        {
            return mapped;
        }

        return type switch
        {
            TypeSpec spec => spec.Definition.GetSpec(ImmutableArray.CreateRange(
                spec.GenericParams.Select(argument => Substitute(argument, genericMap)))),
            ArrayType array => Substitute(array.ElemType, genericMap).CreateArray(),
            MDArrayType array => new MDArrayType(Substitute(array.ElemType, genericMap), array.Rank,
                array.LowerBounds, array.Sizes, array.ElementModifiers),
            ByrefType byref => Substitute(byref.ElemType, genericMap).CreateByref(),
            PointerType pointer => Substitute(pointer.ElemType, genericMap).CreatePointer(),
            _ => type
        };
    }
}
