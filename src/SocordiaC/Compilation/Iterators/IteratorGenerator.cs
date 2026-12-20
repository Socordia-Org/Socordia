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
        TypeDefOrSpec nonGenericEnumerable = (TypeDefOrSpec)resolver.Import(typeof(System.Collections.IEnumerable));
        TypeDefOrSpec nonGenericEnumerator = (TypeDefOrSpec)resolver.Import(typeof(System.Collections.IEnumerator));

        if (info.IsGeneric)
        {
            genericEnumerableSpec = ((TypeDefOrSpec)resolver.Import(typeof(IEnumerable<>)))
                .GetSpec(ImmutableArray.Create<TypeDesc>(element));
            genericEnumeratorSpec = ((TypeDefOrSpec)resolver.Import(typeof(IEnumerator<>)))
                .GetSpec(ImmutableArray.Create<TypeDesc>(element));
        }

        if (info.IsGeneric)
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

        var receiverArgument = def.IsStatic ? null : def.Body!.Args[0];
        var receiverType = receiverArgument?.ResultType is ByrefType receiverByref
            ? receiverByref.ElemType
            : receiverArgument?.ResultType;
        receiverType = receiverType is null ? null : Substitute(receiverType, genericMap);
        var receiverField = receiverType is null
            ? null
            : FieldToken(stateMachine.CreateField("__self", new TypeSig(receiverType), FieldAttributes.Private));

        var astParameters = node.Signature.Parameters.ToList();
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
        // from there until the next yield, a yield break or the end.
        var moveNext = stateMachine.CreateMethod("MoveNext", new TypeSig(PrimType.Bool), [thisParam],
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
            | MethodAttributes.NewSlot);
        moveNext.Body = new MethodBody(moveNext);
        {
            var entry = moveNext.Body.CreateBlock();
            var start = moveNext.Body.CreateBlock();
            start.SetName("start");
            var builder = new IRBuilder(start);
            var moveNextThis = moveNext.Body.Args[0];
            var entryBuilder = new IRBuilder(entry);

            Value? selfValue = null;
            if (receiverField is not null)
            {
                if (receiverArgument!.ResultType is ByrefType)
                {
                    var address = new FieldAddrInst(receiverField, moveNextThis, false);
                    entry.InsertFirst(address);
                    selfValue = address;
                }
                else
                {
                    selfValue = entryBuilder.CreateFieldLoad(receiverField, moveNextThis);
                }
            }

            var (sourceName, sourceText) = DebugLocations.SourceOf(context, node);

            var scope = ((Scope)node.Root.Tag!).CreateChildScope();

            var paramSlots = new Dictionary<LocalSlot, FieldDesc>();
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
                // The parameter is passed to the stub, which stores it in the field. Reading it back into a slot
                // makes it an ordinary local; lifting then points the slot at the same field again.
                builder.CreateStore(slot, builder.CreateFieldLoad(paramFields[index], moveNextThis));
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
                MoveNextThis = moveNextThis,
                ElementType = element
            };

            var bodyCompilation = new BodyCompilation(context, moveNext, builder, scope)
            {
                SourceName = sourceName,
                SourceText = sourceText,
                IsExpressionBody = false,
                CapturedNames = LambdaCaptures.NamesReadByLambdas(node.Body!),
                Iterator = iterator,
                MemberOwner = (TypeDefOrSpec)fieldOwner,
                HasReceiver = !def.IsStatic,
                ReceiverOverride = selfValue
            };

            foreach (var statement in node.Body!.Children.ToList())
            {
                BodyCompilation.ListenWithLocation(bodyCompilation, statement);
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

            // State 0 starts the body, state k (1..n) resumes after the k-th yield.
            var targets = new List<BasicBlock> { start };
            targets.AddRange(iterator.ResumeBlocks);
            var stateLoad = entryBuilder.CreateFieldLoad(stateField, moveNextThis);
            var sw = new SwitchInst(stateLoad, finish, [.. targets]);
            entry.SetBranch(sw);

            // Lift every local of MoveNext into a field of the state machine, so it survives a suspension. Parameters
            // keep the field the stub already stored them in.
            var localIndex = 0;
            foreach (var slot in moveNext.Body.LocalVars().ToList())
            {
                if (!paramSlots.TryGetValue(slot, out var field))
                {
                    field = FieldToken(stateMachine.CreateField($"__local{localIndex++}", new TypeSig(slot.Type),
                        FieldAttributes.Private));
                }

                var address = new FieldAddrInst(field, moveNextThis, false);
                entry.InsertFirst(address);
                slot.ReplaceUses(address);
                slot.Remove();
            }

            var sequencePoints = DebugLocations.SequencePointsFor(context, moveNext, sourceName, sourceText);
            moveNext.ILBody = ILGenerator.GenerateCode(moveNext.Body, sequencePoints);
            sequencePoints?.BuildAndReplace();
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

        var dispose = stateMachine.CreateMethod("Dispose", new TypeSig(PrimType.Void), [thisParam],
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig
            | MethodAttributes.NewSlot);
        dispose.Body = new MethodBody(dispose);
        {
            var builder = new IRBuilder(dispose.Body.CreateBlock());
            builder.CreateFieldStore(stateField, dispose.Body.Args[0], ConstInt.CreateI(-1));
            builder.CreateReturn();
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

        if (!info.IsEnumerator)
        {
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
            SourceText = stubSourceText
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
