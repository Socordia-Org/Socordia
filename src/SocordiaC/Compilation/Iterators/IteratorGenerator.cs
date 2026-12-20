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

        var stateMachine = module.CreateType(declaring.Namespace, $"<iterator>{NextIndex()}",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, resolver.SysTypes.Object);
        stateMachine.AddCompilerGeneratedAttribute(context.Compilation);

        var element = info.ElementType;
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

        var stateField = stateMachine.CreateField("state", new TypeSig(PrimType.Int32), FieldAttributes.Private);
        var currentField = stateMachine.CreateField("current", new TypeSig(element), FieldAttributes.Private);

        var astParameters = node.Signature.Parameters.ToList();
        var paramFields = new List<FieldDef>();
        var paramTypes = new List<TypeDesc>();
        for (var index = 0; index < astParameters.Count; index++)
        {
            var type = def.Body!.Args[index].ResultType;
            paramTypes.Add(type);
            paramFields.Add(stateMachine.CreateField($"__p{index}", new TypeSig(type), FieldAttributes.Private));
        }

        // Constructor: calls object's constructor and stores the iterator arguments in fields.
        var ctorParameters = new List<ParamDef> { new(new TypeSig(stateMachine), "this") };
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
            for (var index = 0; index < paramFields.Count; index++)
            {
                builder.CreateFieldStore(paramFields[index], ctor.Body.Args[0], ctor.Body.Args[index + 1]);
            }

            builder.CreateReturn();
            ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);
        }

        var thisParam = new ParamDef(new TypeSig(stateMachine), "this");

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

            var (sourceName, sourceText) = DebugLocations.SourceOf(context, node);

            var scope = ((Scope)node.Root.Tag!).CreateChildScope();

            var paramSlots = new Dictionary<LocalSlot, FieldDef>();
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

            var fieldOwner = declaring.GenericParams.Length > 0 ? declaring.SelfType() : declaring;
            foreach (var field in Utils.InstanceFieldsOf(fieldOwner))
            {
                if (field.IsStatic)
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
                Iterator = iterator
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
            var entryBuilder = new IRBuilder(entry);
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
                    field = stateMachine.CreateField($"__local{localIndex++}", new TypeSig(slot.Type),
                        FieldAttributes.Private);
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
                var arguments = paramFields
                    .Select(field => builder.CreateFieldLoad(field, thisArg))
                    .ToArray();
                Value instance = builder.CreateNewObj(ctor, arguments);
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

        Value newInstance = stubBuilder.CreateNewObj(ctor, [.. def.Body.Args.Cast<Value>()]);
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
        TypeDefOrSpec { IsValueType: true } => true,
        _ => false
    };
}
