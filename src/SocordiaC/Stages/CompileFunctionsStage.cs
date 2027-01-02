using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Compilation;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Iterators;
using SocordiaC.Compilation.Listeners.Body;
using Socordia.CodeAnalysis.AST.Statements;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Stages;

public class CompileFunctionsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        Mappings.FunctionNodes.Clear();
        foreach (var (mappedNode, mappedMethod) in Mappings.AllFunctions())
        {
            Mappings.FunctionNodes[mappedMethod] = mappedNode;
        }

        // Every signature is collected by now, so the functions that take a tree are known before the bodies.
        context.TreeCallees.UnionWith(Utils.TreeCalleeNames(Mappings.AllFunctions().Select(function => (MethodDesc)function.Item2)));

        foreach (var (node, def) in Mappings.AllFunctions())
        {
            // A copy of an `implement ... with` block compiles its body with `SELF` set to the type of that copy.
            Mappings.CurrentSelf = Mappings.SelfTypes.TryGetValue(def, out var copySelf) ? copySelf : null;

            if (node.HasModifier(Modifier.Async) && node.Body is not null
                && RuntimeAsync.TryGetResultType(def.ReturnType, out _))
            {
                def.ImplAttribs |= RuntimeAsync.AsyncMethodImpl;
            }

            // A signature without a body (an abstract member, or an extern function) has no IL to compile. An extern
            // function that was written with a body has no IR body either, because its error is already reported.
            if (node.Body is null || def.Body is null)
                continue;

            var iteratorAnalysis = IteratorAnalysis.Analyze(node, def);
            if (iteratorAnalysis.HasYield)
            {
                if (IteratorAnalysis.CanGenerate(node, def, iteratorAnalysis))
                {
                    IteratorGenerator.Generate(context, node, def, iteratorAnalysis.ReturnInfo!);
                }
                else
                {
                    EmitInvalidIteratorStub(def);
                }

                continue;
            }

            var builder = new IRBuilder(def.Body!.CreateBlock());

            var astParameters = node.Signature.Parameters.ToList();
            var firstParameter = def.Body.Args.Length - astParameters.Count;

            var scope = ((Scope)node.Root.Tag!).CreateChildScope();
            var capturedNames = node.Body is null
                ? new HashSet<string>()
                : LambdaCaptures.NamesReadByLambdas(node.Body, context.TreeCallees,
                    def.ReturnType is TypeSpec { Definition.Name: "Expression`1" });
            for (var i = 0; i < def.Body.Args.Length; i++)
            {
                var arg = def.Body.Args[i];
                var param = def.Params[i];
                var astParameter = i >= firstParameter && i - firstParameter < astParameters.Count
                    ? astParameters[i - firstParameter]
                    : null;
                var tags = astParameter is not null
                    ? TagChecks.TagsOf(astParameter.Type,
                        arg.ResultType is ByrefType byrefType ? byrefType.ElemType : arg.ResultType,
                        def.Definition.DeclaringType)
                    : [];
                var isMutable = astParameter?.IsMutable ?? false;

                List<string?>? elementNames = astParameter?.Type is TupleTypeName { ElementNames.Count: > 0 } tupleType
                    ? new List<string?>(tupleType.ElementNames)
                    : null;

                var parameter = new ParameterScopeItem
                {
                    Name = arg.Name, Arg = arg, Parameter = param, Tags = tags, IsMutable = isMutable,
                    ElementNames = elementNames
                };

                // A struct that is passed by value has no storage of its own in the callee: the argument is the value
                // itself, so a member write cannot reach it, and a member that takes a pointer (a property getter for
                // instance) rejects it. The value is copied into a local at entry, which provides the pointer. A
                // `mut` parameter is copied for the same reason: its writes go to the local, while a plain parameter
                // has no writable storage. An `out` parameter is a pointer already and keeps its argument.
                // A parameter that a lambda reads lives in a box, as a `let` variable does, so the lambda and the function
                // share it.
                if (node.Body is not null && !parameter.IsOut && capturedNames.Contains(arg.Name))
                {
                    scope.Add(CapturedBoxes.Declare(
                        new BodyCompilation(context, def, builder, scope) { CapturedNames = capturedNames },
                        arg.Name, arg.ResultType, arg, isMutable, tags, elementNames));
                    continue;
                }

                if (node.Body is not null && !parameter.IsOut
                    && (isMutable || arg.ResultType is TypeDefOrSpec { IsValueType: true }))
                {
                    var slot = def.Body.CreateVar(arg.ResultType, arg.Name);
                    builder.CreateStore(slot, arg);
                    scope.Add(new VariableScopeItem
                    {
                        Name = arg.Name, Slot = slot, IsMutable = isMutable, Tags = tags, ElementNames = elementNames
                    });
                    continue;
                }

                scope.Add(parameter);
            }

            // The fields of the declaring type are in scope, so a member can read and assign them by name. Inside a
            // generic type the fields are reached through the spec with its own parameters, which is what the field
            // tokens of the method body have to reference.
            var declaringType = def.Definition.DeclaringType;
            var fieldOwner = declaringType.GenericParams.Length > 0 ? declaringType.SelfType() : declaringType;
            foreach (var field in Utils.InstanceFieldsOf(fieldOwner))
            {
                if (field.IsStatic || !def.IsStatic)
                {
                    scope.Add(new FieldScopeItem { Name = field.Name, Field = field });
                }
            }

            EmitParameterNullChecks(builder, node, context);
            
            var (sourceName, sourceText) = DebugLocations.SourceOf(context, node);
            var bodyScope = scope.CreateChildScope();
            bodyScope.IsBlockScope = true;
            var bodyCompilation = new BodyCompilation(context, def, builder, bodyScope)
            {
                SourceName = sourceName,
                SourceText = sourceText,
                IsExpressionBody = node.IsExpressionBody,
                CapturedNames = capturedNames,
                RootScope = scope
            };

            if (def.IsConstructor)
            {
                EmitBaseConstructorCall(def, bodyCompilation, node as ConstructorDefinition);
            }

            EmitParameterTagChecks(bodyCompilation, node, astParameters, firstParameter);
            EmitParameterPatterns(bodyCompilation, astParameters);

            var effectiveReturnType = RuntimeAsync.EffectiveReturnType(def);

            if (!node.Body.HasChildren)
            {
                // A body-less function must still return a value matching its signature.
                builder.Emit(effectiveReturnType == PrimType.Void
                    ? new ReturnInst()
                    : new ReturnInst(builder.CreateDefaultOf(effectiveReturnType)));
            }
            else
            {
                if (node.IsExpressionBody || node.Body is null)
                {
                    BodyCompilation.ListenWithLocation(bodyCompilation, node);
                }
                else
                {
                    // Each statement of a block body gets its own location, so it becomes its own sequence point.
                    foreach (var statement in node.Body.Children.ToList())
                    {
                        BodyCompilation.ListenWithLocation(bodyCompilation, statement);
                    }

                    if (!IsTerminated(builder.Block))
                    {
                        ScopeCleanup.EmitScope(bodyCompilation, bodyScope);
                    }
                }

                // Only close the block if the body did not already end it (for example with a throw or return).
                if (effectiveReturnType == PrimType.Void && !IsTerminated(builder.Block))
                {
                    builder.Emit(new ReturnInst());
                }
            }

            // The sequence point builder turns each instruction's debug location into a sequence point and
            // attaches the method's debug symbols. Without it the locations are dropped and no PDB is written.
            var sequencePoints = DebugLocations.SequencePointsFor(context, def, sourceName, sourceText);

            // Cilica verifies the IR against the method's declared return type. Runtime-async methods return
            // Task/ValueTask in metadata, while their IL `ret` carries the awaited result (or nothing). Verify and
            // emit with the logical return type, then restore the metadata signature before the module is saved.
            var declaredReturn = def.ReturnParam.Sig;
            TypeDesc awaitedResult = PrimType.Void;
            var useLogicalReturn = RuntimeAsync.IsRuntimeAsync(def)
                                   && RuntimeAsync.TryGetResultType(def.ReturnType, out awaitedResult);
            if (useLogicalReturn)
            {
                def.ReturnParam.Sig = new TypeSig(awaitedResult);
            }

            try
            {
                def.ILBody = ILGenerator.GenerateCode(def.Body, sequencePoints);
            }
            // A returned value of the wrong type is only found by the verification of the IR.
            catch (Exception exception) when (exception.Message.Contains("Return value must match the method signature"))
            {
                node.AddError($"Type mismatch: '{def.Name}' returns a value that is no '{def.ReturnType.Name}'");
            }
            finally
            {
                if (useLogicalReturn)
                {
                    def.ReturnParam.Sig = declaredReturn;
                }
            }

            sequencePoints?.BuildAndReplace();
            SpliceIlBlocks(def, sourceName, sourceText, sequencePoints is not null);
            if (sequencePoints is not null)
                DebugLocations.AttachLocalScopes(def);
        }

        Mappings.CurrentSelf = null;
        EmitGlobalInitializers(context);
        // Bodies can introduce more composed units. Register them before the first user initializer runs.
        ModuleInitializerEmitter.Emit(context);

        return await next.Invoke(context);
    }

    // The listener emits two nop markers per block. Keep them as anchors for branches in the surrounding IL.
    private static void SpliceIlBlocks(MethodDef def, string sourceName, string sourceText, bool debug)
    {
        if (!Mappings.PendingIl.TryGetValue(def, out var plans) || def.ILBody is not { } body)
        {
            return;
        }

        Mappings.PendingIl.Remove(def);
        var locals = def.Body!.LocalVars().ToList();
        var list = body.Instructions.ToList();
        var oldOffsets = list.Select(instruction => instruction.Offset).ToList();

        // Parallel to `list`: the old index a generated instruction came from, or (plan, plan-local index) for a
        // spliced one. Used to resolve labels and remap the generated branches and exception regions.
        var owners = list.Select((_, index) => (object?)index).ToList();

        var usedMarkers = new HashSet<int>();
        foreach (var plan in plans)
        {
            var resolved = new List<ILInstruction>(plan.Instructions.Count);
            for (var i = 0; i < plan.Instructions.Count; i++)
            {
                var instruction = plan.Instructions[i];
                if (instruction.Operand is IlLocalOperand local)
                {
                    var index = locals.IndexOf(local.Slot);
                    if (index < 0 || body.Locals is null || index >= body.Locals.Length)
                    {
                        plan.Node.AddError("Inline IL local operand was not found in the generated locals");
                        resolved.Add(instruction);
                    }
                    else
                    {
                        // The writer expects the local index, not the `ILVariable` (which only the locals table holds).
                        resolved.Add(new ILInstruction(instruction.OpCode, index));
                    }
                }
                else if (instruction.Operand is IlPrefixOperand)
                {
                    resolved.Add(new ILInstruction(instruction.OpCode, ResolvePrefixOperand(plan, i, def)));
                }
                else
                {
                    resolved.Add(instruction);
                }
            }

            var firstNop = Enumerable.Range(0, list.Count).FirstOrDefault(i =>
                list[i].OpCode == ILCode.Nop && owners[i] is int index && !usedMarkers.Contains(index), -1);
            var secondNop = firstNop + 1;
            if (firstNop >= 0 && secondNop < list.Count && list[secondNop] is
                { OpCode: ILCode.Br or ILCode.Br_S, Operand: int continuation })
            {
                secondNop = Enumerable.Range(0, list.Count).FirstOrDefault(i =>
                    list[i].OpCode == ILCode.Nop && owners[i] is int index && oldOffsets[index] == continuation, -1);
            }

            if (firstNop < 0 || secondNop < 0 || secondNop >= list.Count || list[secondNop].OpCode != ILCode.Nop
                || owners[secondNop] is not int continuationIndex)
            {
                plan.Node.AddError("Inline IL splice point was not found in the generated IL");
                continue;
            }

            var entryIndex = (int)owners[firstNop]!;
            usedMarkers.Add(entryIndex);
            usedMarkers.Add(continuationIndex);

            var insertion = firstNop + 1;
            list.InsertRange(insertion, resolved);
            owners.InsertRange(insertion, resolved.Select((_, index) => (object?)(plan, index)));

            if (plan.StoreLocal is not null)
            {
                // The default push in the continuation is replaced by the raw value carried from the entry.
                var continuationAt = owners.IndexOf(continuationIndex);
                var defaultAt = continuationAt + 1;
                var removed = DefaultPushLength(list, defaultAt);
                if (removed == 0)
                {
                    plan.Node.AddError("Inline IL result placeholder was not found in the generated IL");
                }
                else
                {
                    list.RemoveRange(defaultAt, removed);
                    owners.RemoveRange(defaultAt, removed);
                }
            }

            body.MaxStack = Math.Max(body.MaxStack, plan.MaxStack);
        }

        var oldToNew = OldToNewInstructionIndices(owners, oldOffsets.Count);
        var offsets = LayoutIl(list, owners, oldOffsets, oldToNew);

        // Remap exception clauses from old offsets to new offsets.
        if (body.ExceptionClauses is { Length: > 0 } clauses)
        {
            foreach (var clause in clauses)
            {
                clause.TryStart = offsets[oldToNew[OldIndexOfOffset(clause.TryStart, oldOffsets)]];
                clause.TryEnd = offsets[oldToNew[OldIndexOfOffset(clause.TryEnd, oldOffsets)]];
                clause.HandlerStart = offsets[oldToNew[OldIndexOfOffset(clause.HandlerStart, oldOffsets)]];
                clause.HandlerEnd = offsets[oldToNew[OldIndexOfOffset(clause.HandlerEnd, oldOffsets)]];
                if (clause.Kind == System.Reflection.Metadata.ExceptionRegionKind.Filter)
                {
                    clause.FilterStart = offsets[oldToNew[OldIndexOfOffset(clause.FilterStart, oldOffsets)]];
                }
            }

            body.ExceptionClauses = clauses;
        }

        if (debug && def.Module.GetDebugSymbols(create: false) is { } debugSymbols
            && debugSymbols.GetMethodSymbols(def) is { } symbols)
        {
            int Relocate(int offset) => offsets[oldToNew[OldIndexOfOffset(offset, oldOffsets)]];
            var points = new SortedDictionary<int, Cilica.AsmIO.SequencePoint>();
            foreach (var original in symbols.SequencePoints)
            {
                var point = original;
                point.Offset = Relocate(point.Offset);
                points.TryAdd(point.Offset, point);
            }

            for (var i = 0; i < owners.Count; i++)
            {
                if (owners[i] is (IlSplicePlan plan, int local) && plan.SourceSpans.TryGetValue(local, out var span)
                    && DebugLocations.For(span, sourceName, sourceText) is { } loc)
                {
                    points[offsets[i]] = new Cilica.AsmIO.SequencePoint
                    {
                        Offset = offsets[i], Document = loc.Document,
                        StartLine = loc.StartLine, EndLine = loc.EndLine,
                        StartColumn = loc.StartColumn, EndColumn = loc.EndColumn
                    };
                }
            }

            debugSymbols.SetMethodSymbols(def, new MethodDebugSymbols
            {
                Document = symbols.Document,
                SequencePoints = points.Values.Where(point => point.Offset < offsets[^1]).ToList(),
                StateMachineKickoffMethod = symbols.StateMachineKickoffMethod,
                LocalScopes = symbols.LocalScopes?.Select(scope => new DebugLocalScope
                {
                    StartOffset = Relocate(scope.StartOffset),
                    EndOffset = scope.EndOffset is { } end ? Relocate(end) : null,
                    Variables = scope.Variables
                }).ToList()
            });
        }

        body.Instructions = new ArraySegment<ILInstruction>(list.ToArray());
    }

    private static object? ResolvePrefixOperand(SocordiaC.Compilation.Listeners.Body.IlSplicePlan plan,
        int instructionIndex, MethodDef def)
    {
        if (!plan.PrefixOperands.TryGetValue(instructionIndex, out var text))
        {
            return null;
        }

        var instruction = plan.Instructions[instructionIndex];
        if (instruction.OpCode == ILCode.Constrained_)
        {
            var type = Utils.TryGetTypeFromNode(TypeNameOf(text), def.DeclaringType, plan.Node)
                ?? Utils.TryGetTypeFromNode(new Socordia.CodeAnalysis.AST.TypeNames.SimpleTypeName(text.Split('.').Last()),
                    def.DeclaringType, plan.Node);
            if (type is null)
            {
                plan.Node.AddError($"Inline IL constrained type '{text}' was not found");
            }

            return type;
        }

        return int.TryParse(text, out var alignment) ? alignment : 1;
    }

    private static Socordia.CodeAnalysis.AST.TypeNames.TypeName TypeNameOf(string text)
    {
        var parts = text.Split('.');
        if (parts.Length == 1)
        {
            return new Socordia.CodeAnalysis.AST.TypeNames.SimpleTypeName(parts[0]);
        }

        Socordia.CodeAnalysis.AST.AstNode current =
            new Socordia.CodeAnalysis.AST.Identifier(parts[0]);
        for (var i = 1; i < parts.Length; i++)
        {
            current = new Socordia.CodeAnalysis.AST.Expressions.BinaryOperatorExpression(".", current,
                new Socordia.CodeAnalysis.AST.Identifier(parts[i]));
        }

        return new Socordia.CodeAnalysis.AST.TypeNames.QualifiedTypeName(
            (Socordia.CodeAnalysis.AST.Expressions.BinaryOperatorExpression)current);
    }

    private static int DefaultPushLength(List<ILInstruction> list, int start)
    {
        if (start >= list.Count)
            return 0;

        var opcode = list[start].OpCode;
        if (opcode == ILCode.Ldnull || opcode.ToString().StartsWith("Ldc_", StringComparison.Ordinal))
            return 1;

        // A value type's default is initialized in a temporary and then loaded, even if the result store is elided.
        if (start + 2 < list.Count && opcode is ILCode.Ldloca or ILCode.Ldloca_S
            && list[start + 1].OpCode == ILCode.Initobj
            && list[start + 2].OpCode is ILCode.Ldloc or ILCode.Ldloc_S or ILCode.Ldloc_0 or ILCode.Ldloc_1
                or ILCode.Ldloc_2 or ILCode.Ldloc_3)
            return 3;

        return 0;
    }

    private static int OldIndexOfOffset(int offset, IReadOnlyList<int> oldOffsets)
    {
        for (var i = 0; i < oldOffsets.Count; i++)
        {
            if (oldOffsets[i] >= offset)
            {
                return i;
            }
        }

        return oldOffsets.Count;
    }

    private static int[] OldToNewInstructionIndices(List<object?> owners, int originalCount)
    {
        var indices = new int[originalCount + 1];
        Array.Fill(indices, -1);
        for (var i = 0; i < owners.Count; i++)
        {
            if (owners[i] is int oldIndex)
                indices[oldIndex] = i;
        }

        indices[originalCount] = owners.Count;
        for (var i = originalCount - 1; i >= 0; i--)
        {
            if (indices[i] < 0)
                indices[i] = indices[i + 1];
        }

        return indices;
    }

    private static int[] LayoutIl(List<ILInstruction> list, List<object?> owners,
        IReadOnlyList<int> oldOffsets, IReadOnlyList<int> oldToNew)
    {
        var labelTargets = new Dictionary<int, int>();
        var switchTargets = new Dictionary<int, int[]>();
        int MapOffset(int offset) => oldToNew[OldIndexOfOffset(offset, oldOffsets)];

        for (var i = 0; i < list.Count; i++)
        {
            var instruction = list[i];
            if (owners[i] is (IlSplicePlan plan, int local))
            {
                switch (plan.Instructions[local].Operand)
                {
                    case IlLabelOperand label:
                        labelTargets[i] = FinalIndexOf(owners, plan, plan.Labels[label.Label]);
                        break;
                    case IlSwitchOperand targets:
                        switchTargets[i] = targets.Labels
                            .Select(name => FinalIndexOf(owners, plan, plan.Labels[name])).ToArray();
                        // GetSize reads the length of the switch operand before offsets are known.
                        list[i] = new ILInstruction(instruction.OpCode, new int[targets.Labels.Count]);
                        break;
                }
            }
            else if (instruction.OpCode == ILCode.Switch && instruction.Operand is int[] targets)
            {
                switchTargets[i] = targets.Select(MapOffset).ToArray();
            }
            else if (IsBranch(instruction.OpCode) && instruction.Operand is int target)
            {
                labelTargets[i] = MapOffset(target);
            }
        }

        while (true)
        {
            var changed = false;
            var offset = 0;
            var offsets = new int[list.Count + 1];
            for (var i = 0; i < list.Count; i++)
            {
                offsets[i] = offset;
                offset += list[i].GetSize();
            }

            offsets[list.Count] = offset;

            for (var i = 0; i < list.Count; i++)
            {
                var instruction = list[i];
                if (labelTargets.TryGetValue(i, out var targetIndex))
                {
                    var relative = offsets[targetIndex] - (offsets[i] + instruction.GetSize());
                    var widened = WidenBranch(instruction.OpCode, relative);
                    if (widened != instruction.OpCode)
                    {
                        changed = true;
                    }

                    list[i] = new ILInstruction(widened, offsets[targetIndex]) { Offset = offsets[i] };
                }
                else if (switchTargets.TryGetValue(i, out var targets))
                {
                    list[i] = new ILInstruction(instruction.OpCode,
                        targets.Select(at => offsets[at]).ToArray()) { Offset = offsets[i] };
                }
                else
                {
                    list[i] = new ILInstruction(instruction.OpCode, instruction.Operand) { Offset = offsets[i] };
                }
            }

            if (!changed)
            {
                return offsets;
            }
        }
    }

    private static int FinalIndexOf(List<object?> owners,
        IlSplicePlan plan, int localIndex)
    {
        for (var i = 0; i < owners.Count; i++)
        {
            if (owners[i] is not (IlSplicePlan owner, int local) || !ReferenceEquals(owner, plan))
                continue;

            if (local == localIndex)
                return i;

            if (local + 1 == localIndex && localIndex == plan.Instructions.Count)
                return i + 1;
        }

        return owners.Count;
    }

    private static ILCode WidenBranch(ILCode opcode, int relative) =>
        opcode is ILCode.Br_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Br
        : opcode is ILCode.Brtrue_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Brtrue
        : opcode is ILCode.Brfalse_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Brfalse
        : opcode is ILCode.Beq_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Beq
        : opcode is ILCode.Bge_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Bge
        : opcode is ILCode.Bgt_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Bgt
        : opcode is ILCode.Ble_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Ble
        : opcode is ILCode.Blt_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Blt
        : opcode is ILCode.Bne_Un_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Bne_Un
        : opcode is ILCode.Bge_Un_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Bge_Un
        : opcode is ILCode.Bgt_Un_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Bgt_Un
        : opcode is ILCode.Ble_Un_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Ble_Un
        : opcode is ILCode.Blt_Un_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Blt_Un
        : opcode is ILCode.Leave_S && relative is < sbyte.MinValue or > sbyte.MaxValue ? ILCode.Leave
        : opcode;

    private static bool IsBranch(ILCode opcode) => opcode is
        ILCode.Br or ILCode.Brtrue or ILCode.Brfalse or ILCode.Beq or ILCode.Bne_Un
        or ILCode.Bge or ILCode.Bge_Un or ILCode.Bgt or ILCode.Bgt_Un
        or ILCode.Ble or ILCode.Ble_Un or ILCode.Blt or ILCode.Blt_Un or ILCode.Leave
        || WidenBranch(opcode, sbyte.MaxValue + 1) != opcode;

    // Stores each global's value in a static constructor of its owning Globals type. Literals are constants from the
    // collection; other initializers are compiled here, once constructors and methods exist.
    private static void EmitGlobalInitializers(Driver context)
    {
        var types = new List<TypeDef>();
        // A generic type's literal static fields are read as their values (see the static field access), so the type
        // needs no initializer of its own, and the runtime cannot run one for the open definition.
        var nonGenericInitializers = context.GlobalInitializers
            .Where(item => item.Field.DeclaringType.GenericParams.Length == 0)
            .ToList();
        foreach (var (field, _) in nonGenericInitializers)
        {
            if (!types.Any(type => ReferenceEquals(type, field.DeclaringType)))
            {
                types.Add(field.DeclaringType);
            }
        }

        foreach (var (field, _) in context.GlobalInitializerNodes)
        {
            if (!types.Any(type => ReferenceEquals(type, field.DeclaringType)))
            {
                types.Add(field.DeclaringType);
            }
        }

        foreach (var type in types)
        {
            var cctor = type.CreateMethod(".cctor", new TypeSig(PrimType.Void), [],
                MethodAttributes.Static | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
            cctor.AddCompilerGeneratedAttribute(context.Compilation);
            cctor.Body = new Cilica.IR.MethodBody(cctor);

            var builder = new IRBuilder(cctor.Body.CreateBlock());

            foreach (var (field, value) in context.GlobalInitializers
                         .Where(item => ReferenceEquals(item.Field.DeclaringType, type)))
            {
                // Static fields take no instance operand.
                builder.CreateFieldStore(field, null!, value);
            }

            var pending = context.GlobalInitializerNodes
                .Where(item => ReferenceEquals(item.Field.DeclaringType, type)).ToList();
            if (pending.Count > 0)
            {
                var firstNode = pending[0].Node;
                var scope = ((Scope)firstNode.Root.Tag!).CreateChildScope();
                foreach (var field in type.Fields.Where(field => field.IsStatic))
                {
                    scope.Add(new FieldScopeItem { Name = field.Name, Field = field });
                }

                var bodyCompilation = new BodyCompilation(context, cctor, builder, scope) { RootScope = scope };
                foreach (var (field, node) in pending)
                {
                    var value = Utils.CreateValue(node.Initializer, bodyCompilation, expected: field.Type);
                    if (value is Instruction { Block: null } instruction)
                    {
                        builder.Emit(instruction);
                    }

                    if (value.ResultType != field.Type)
                    {
                        if (!ImplicitTypeCastTable.CanAssignTo(value.ResultType, field.Type))
                        {
                            node.Initializer.AddError(
                                $"Type mismatch: declared '{field.Type.Name}' but value is '{value.ResultType.Name}'");
                            continue;
                        }

                        value = Utils.ConvertTo(value, field.Type, bodyCompilation);
                    }

                    TagChecks.Validate(value, TagChecks.TagsOf(node.Type, field.Type, type), field.Type,
                        node.Initializer, bodyCompilation, isParameter: false, field.Name, null);

                    builder.CreateFieldStore(field, null!, value);
                }
            }

            builder.Emit(new ReturnInst());
            cctor.ILBody = ILGenerator.GenerateCode(cctor.Body);
        }
    }

    private static bool IsTerminated(BasicBlock block)
    {
        var last = block.Last;
        return last is ReturnInst or ThrowInst or BranchInst;
    }

    // A constructor written in the source calls the constructor of its base class first, the way the runtime expects.
    // The base constructor with the same parameter count is used when it exists, so the arguments pass through.
    private static void EmitBaseConstructorCall(MethodDef def, BodyCompilation compilation,
        ConstructorDefinition? declared)
    {
        if (!def.IsConstructor || def.IsStatic || def.IsStaticConstructor)
        {
            return;
        }

        var declaring = def.Definition.DeclaringType;
        if (declaring.IsValueType || declaring.IsInterface || declaring.BaseType is not TypeDefOrSpec baseType
            || (baseType.Namespace == "System" && (baseType.Name == "Object" || baseType.Name == "ValueType")))
        {
            return;
        }

        var constructors = baseType.Methods.Where(method => method.IsConstructor && !method.IsStatic).ToList();
        if (constructors.Count == 0)
        {
            return;
        }

        // Arguments written in the class header decide which base constructor is called: their count plus the receiver.
        var written = declared?.BaseArguments ?? [];
        var wantedCount = written.Count > 0 ? written.Count + 1 : def.ParamSig.Count;
        var baseCtor = constructors.FirstOrDefault(method => method.ParamSig.Count == wantedCount)
                       ?? constructors.OrderBy(method => Math.Abs(method.ParamSig.Count - wantedCount))
                           .ThenBy(method => method.ParamSig.Count).First();

        var arguments = new List<Value> { def.Body.Args[0] };
        for (var index = 1; index < baseCtor.ParamSig.Count; index++)
        {
            var parameterType = baseCtor.ParamSig[index].Type;

            // The arguments written in the class header are evaluated as they are, so `class Audi : Car("Red")` passes
            // "Red" on. Otherwise the parameters of the constructor pass through.
            if (written.Count > 0)
            {
                var value = Utils.CreateValue(written[index - 1], compilation);
                arguments.Add(Utils.ConvertTo(value, parameterType, compilation));
                continue;
            }

            Value argument = index < def.Body.Args.Length
                             && ImplicitTypeCastTable.CanAssignTo(def.Body.Args[index].ResultType, parameterType)
                ? Utils.ConvertTo(def.Body.Args[index], parameterType, compilation)
                : compilation.Builder.CreateDefaultOf(parameterType);
            arguments.Add(argument);
        }

        compilation.Builder.CreateCall(baseCtor, [.. arguments]);
    }

    // `(x, y): Point` binds its names from the argument before the body runs. The argument is destructured by the same
    // `let (x, y)` lowering a statement uses, so a tuple and a type with `Deconstruct` behave the same in both forms.
    internal static void EmitParameterPatterns(BodyCompilation context, IReadOnlyList<ParameterDeclaration> astParameters)
    {
        foreach (var parameter in astParameters.Where(parameter => parameter.PatternNames.Count > 0))
        {
            var tree = parameter.PatternTree ?? new PatternNode(null, []);
            BindPatternLevel(context, parameter, tree, new Identifier(parameter.Name) { Span = parameter.Span });
        }
    }

    // Binds one level of a pattern from the value named `source`. Each part is either a name, bound from the element at its
    // position, or a nested group, which first takes its own element into a hidden name and is then bound from that name.
    private static void BindPatternLevel(BodyCompilation context, ParameterDeclaration parameter, PatternNode level,
        Identifier source)
    {
        var parts = level.Parts;
        var names = new List<Identifier>();
        var nested = new List<(PatternNode Part, Identifier Hidden)>();

        foreach (var part in parts)
        {
            if (part.IsLeaf)
            {
                names.Add(new Identifier(part.Name!) { Span = parameter.Span });
                continue;
            }

            // A hidden name keeps the group's element apart from the names of the body and the other parts.
            var hidden = new Identifier("__pattern_group_" + Guid.NewGuid().ToString("N")) { Span = parameter.Span };
            names.Add(hidden);
            nested.Add((part, hidden));
        }

        // The source is a fresh node: an AST node has one parent, and the source of this level is also used by its parent.
        var sourceNode = new Identifier(source.Name) { Span = parameter.Span };
        var declaration = new DeconstructionStatement(names, sourceNode, parameter.IsMutable) { Span = parameter.Span };
        BodyCompilation.ListenWithLocation(context, declaration);

        // A count mismatch is recorded on the declaration, which has no source position of its own. The message is
        // also put on the parameter, so the mistake is reported where the pattern is written.
        foreach (var error in declaration.Errors)
        {
            parameter.AddError(error.Text);
        }

        foreach (var (part, hidden) in nested)
        {
            BindPatternLevel(context, parameter, part, hidden);
        }
    }

    internal static void EmitParameterTagChecks(BodyCompilation context, FunctionDefinition node,
        IReadOnlyList<ParameterDeclaration> astParameters, int firstParameter)
    {
        var functionName = node.Signature.Name.Name;
        var body = context.Method.Body!;

        for (var index = 0; index < astParameters.Count && firstParameter + index < body.Args.Length; index++)
        {
            var parameter = astParameters[index];
            if (parameter.IsOut)
            {
                continue;
            }

            var arg = body.Args[firstParameter + index];
            var baseType = arg.ResultType is ByrefType byref ? byref.ElemType : arg.ResultType;
            var tags = TagChecks.TagsOf(parameter.Type, baseType, context.Method.Definition.DeclaringType);
            if (tags.Count == 0)
            {
                continue;
            }
            foreach (var tag in tags)
            {
                if (!TagRules.Allows(tag, baseType, context.Method.Definition.DeclaringType))
                {
                    continue;
                }

                TagChecks.EmitRuntimeCheck(context.Builder, arg, baseType, tag, isParameter: true,
                    parameter.Name, functionName, context);
            }
        }
    }

    internal static void EmitParameterNullChecks(IRBuilder builder, FunctionDefinition node, Driver driver)
    {
        for (var i = 0; i < node.Signature.Parameters.Count(); i++)
        {
            var parameter = node.Signature.Parameters.Skip(i).First();

            if (!parameter.AssertNotNull)
            {
                continue;
            }

            // `ForkIf` takes the branch when the condition holds, so the check tests for null.
            var cmp = builder.CreateEq(builder.Method.Args[i], ConstNull.Create());
            var ctor = driver.KnownTypes.ArgumentNullExceptionType!.FindMethod(".ctor",
                new MethodSig(PrimType.Void, [new TypeSig(PrimType.String)]));

            builder.ForkIf(cmp, (irBuilder, _) => {
                var exception = irBuilder.CreateNewObj(ctor, ConstString.Create($"{parameter.Name} cannot be null"));
                irBuilder.Emit(new ThrowInst(exception));
            });
        }
    }

    // An iterator that was rejected by LanguageFeatureStage still needs a valid body so verification reports only
    // the real diagnostic instead of a missing implementation.
    private static void EmitInvalidIteratorStub(MethodDef def)
    {
        var builder = new IRBuilder(def.Body!.CreateBlock());
        var returnType = RuntimeAsync.EffectiveReturnType(def);
        builder.Emit(returnType == PrimType.Void
            ? new ReturnInst()
            : new ReturnInst(builder.CreateDefaultOf(returnType)));

        var declaredReturn = def.ReturnParam.Sig;
        TypeDesc awaitedResult = PrimType.Void;
        var useLogicalReturn = RuntimeAsync.IsRuntimeAsync(def)
                               && RuntimeAsync.TryGetResultType(def.ReturnType, out awaitedResult);
        if (useLogicalReturn)
        {
            def.ReturnParam.Sig = new TypeSig(awaitedResult);
        }

        try
        {
            def.ILBody = ILGenerator.GenerateCode(def.Body);
        }
        finally
        {
            if (useLogicalReturn)
            {
                def.ReturnParam.Sig = declaredReturn;
            }
        }
    }
}