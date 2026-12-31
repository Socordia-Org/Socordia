using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation.Listeners.Body;

// How a raw `il` block ends: it falls through with an empty stack, falls through with one typed value, or
// terminates the method (`ret` / `throw`). Only a falling-through block reaches the IR continuation block.
public enum IlTerminatorKind
{
    Fallthrough,
    Return,
    Throw
}

// A splice plan recorded for one `il` block: the resolved instructions to insert between its two `nop` sentinels
// in the generated IL body. The first sentinel is the last instruction of the entry block (or the placeholder
// store for a typed expression); the second sentinel is the first instruction of the continuation block.
public sealed record IlSplicePlan(
    IlStatement Node,
    IReadOnlyList<ILInstruction> Instructions,
    IReadOnlyDictionary<string, int> Labels,
    IReadOnlyDictionary<int, string> PrefixOperands,
    LocalSlot? StoreLocal,
    int MaxStack,
    IReadOnlyDictionary<int, (int Start, int End)> SourceSpans);

public class IlStatementListener : Listener<BodyCompilation, AstNode, IlStatement>
{
    protected override void ListenToNode(BodyCompilation context, IlStatement node)
    {
        Lower(node, context);
    }

    // Resolves and validates the block, records its splice plan, and (for a typed expression) returns the
    // placeholder value the surrounding code consumes. For a statement block it returns null.
    internal static Value? Lower(IlStatement node, BodyCompilation context)
    {
        if (context.Iterator is not null || RuntimeAsync.IsRuntimeAsync(context.Method))
        {
            node.AddError("Inline IL cannot be used in an async function or iterator");
            return DefaultOf(node, context);
        }

        var instructions = new List<ILInstruction>();
        var labels = new Dictionary<string, int>(StringComparer.Ordinal);
        var prefixOperands = new Dictionary<int, string>();
        var sourceSpans = new Dictionary<int, (int Start, int End)>();
        var stack = new List<TypeDesc>();
        var maxStack = 0;
        var terminated = false;
        var terminator = IlTerminatorKind.Fallthrough;

        void Push(TypeDesc type)
        {
            stack.Add(type);
            maxStack = Math.Max(maxStack, stack.Count);
        }

        TypeDesc Pop(ILInstruction instruction)
        {
            if (stack.Count == 0)
            {
                node.AddError($"Inline IL instruction '{instruction.OpCode}' pops from an empty stack");
                return PrimType.Void;
            }

            var type = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            return type;
        }

        // `self` is argument 0 on an instance method; parameters follow it.
        int ArgOffset() => context.Method.IsStatic ? 0 : 1;

        int ResolveArgumentIndex(string operand, ILInstruction instruction)
        {
            if (int.TryParse(operand, out var index))
            {
                return index;
            }

            foreach (var arg in context.Method.Body!.Args)
            {
                if (arg.Name == operand)
                {
                    return arg.Index;
                }
            }

            if (operand == "self" && ArgOffset() == 1)
            {
                return 0;
            }

            node.AddError($"Inline IL operand '{operand}' is not a parameter of this method");
            return -1;
        }

        LocalSlot? ResolveLocal(string operand)
        {
            if (context.Scope.TryGet<VariableScopeItem>(operand, out var variable) && variable is not null)
            {
                return variable.Slot;
            }

            node.AddError($"Inline IL operand '{operand}' is not a local variable in scope");
            return null;
        }

        int LocalIndex(LocalSlot slot) => context.Method.Body!.LocalVars().ToList().IndexOf(slot);

        // The base mnemonic of an opcode without short-form suffixes (`Ldarg_S` -> `ldarg`, `BnE_Un_S` -> `bne.un`).
        static string BaseKind(ILCode opcode)
        {
            var name = IlOpcodeNames.MnemonicOf(opcode);
            return name.EndsWith(".s", StringComparison.Ordinal) ? name[..^2] : name;
        }

        (string? PrefixOperand, string? Remainder) SplitPrefixOperand(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return (null, null);
            }

            var split = text.IndexOfAny([' ', '\t']);
            return split < 0
                ? (text.Trim(), null)
                : (text[..split].Trim(), text[(split + 1)..].Trim());
        }

        static int BranchPops(ILCode opcode)
        {
            var name = IlOpcodeNames.MnemonicOf(opcode);
            if (name is "br" or "br.s" or "leave" or "leave.s")
            {
                return 0;
            }

            return name is "brtrue" or "brtrue.s" or "brfalse" or "brfalse.s" ? 1 : 2;
        }

        TypeDesc? ResolveType(string operand)
        {
            var text = operand.Trim();
            var isArray = text.EndsWith("[]", StringComparison.Ordinal);
            if (isArray)
            {
                text = text[..^2].Trim();
            }

            var resolved = Utils.TryGetTypeFromNode(TypeNameOf(text),
                context.Method.Definition.DeclaringType, node)
                ?? Utils.TryGetTypeFromNode(new SimpleTypeName(text.Split('.').Last()),
                    context.Method.Definition.DeclaringType, node);

            if (resolved is null)
            {
                node.AddError($"Inline IL type '{operand}' was not found");
                return null;
            }

            return isArray ? resolved.CreateArray() : resolved;
        }

        void EmitArgument(ILCode opcode, string? operand)
        {
            var kind = BaseKind(opcode).Split('.')[0];
            if (operand is null)
            {
                node.AddError($"Inline IL instruction '{IlOpcodeNames.MnemonicOf(opcode)}' needs a parameter name or index");
                return;
            }

            var index = ResolveArgumentIndex(operand, new ILInstruction(ILCode.Ldarg, null));
            if (index < 0 || index >= context.Method.Body!.Args.Length)
            {
                node.AddError($"Inline IL instruction '{IlOpcodeNames.MnemonicOf(opcode)}' operand '{operand}' is out of range");
                return;
            }

            var emitted = kind switch
            {
                "ldarg" => index switch { 0 => ILCode.Ldarg_0, 1 => ILCode.Ldarg_1, 2 => ILCode.Ldarg_2, 3 => ILCode.Ldarg_3, _ => ILCode.Ldarg },
                "ldarga" => ILCode.Ldarga,
                "starg" => ILCode.Starg,
                _ => ILCode.Ldarg
            };
            var hasOperand = emitted is ILCode.Ldarg or ILCode.Ldarga or ILCode.Starg;
            instructions.Add(new ILInstruction(emitted, hasOperand ? (object)index : null));

            var argType = context.Method.Body!.Args[index].ResultType;
            if (kind == "ldarg")
            {
                Push(argType);
            }
            else if (kind == "ldarga")
            {
                Push(argType.CreatePointer());
            }
            else
            {
                Pop(new ILInstruction(emitted, null));
            }
        }

        void EmitLocal(ILCode opcode, string? operand)
        {
            var kind = BaseKind(opcode).Split('.')[0];
            if (operand is null)
            {
                node.AddError($"Inline IL instruction '{IlOpcodeNames.MnemonicOf(opcode)}' needs a local variable name or index");
                return;
            }

            LocalSlot? slot = null;
            int index;
            if (int.TryParse(operand, out var numeric))
            {
                index = numeric;
                var locals = context.Method.Body!.LocalVars().ToList();
                if (index < 0 || index >= locals.Count)
                {
                    node.AddError($"Inline IL local index {index} is out of range");
                    return;
                }

                slot = locals[index];
            }
            else
            {
                slot = ResolveLocal(operand);
                if (slot is null)
                {
                    return;
                }

                index = LocalIndex(slot);
            }

            if (index < 0)
            {
                node.AddError($"Inline IL operand '{operand}' is not a local variable in scope");
                return;
            }

            var emitted = kind switch
            {
                "ldloc" => index switch { 0 => ILCode.Ldloc_0, 1 => ILCode.Ldloc_1, 2 => ILCode.Ldloc_2, 3 => ILCode.Ldloc_3, _ => ILCode.Ldloc },
                "ldloca" => ILCode.Ldloca,
                "stloc" => index switch { 0 => ILCode.Stloc_0, 1 => ILCode.Stloc_1, 2 => ILCode.Stloc_2, 3 => ILCode.Stloc_3, _ => ILCode.Stloc },
                _ => ILCode.Ldloc
            };
            var hasOperand = emitted is ILCode.Ldloc or ILCode.Ldloca or ILCode.Stloc;
            instructions.Add(new ILInstruction(emitted, hasOperand ? new IlLocalOperand(slot) : null));
            if (kind == "stloc")
            {
                Pop(new ILInstruction(emitted, null));
            }
            else
            {
                Push(kind == "ldloca" ? slot.Type.CreatePointer() : slot.Type);
            }
        }

        foreach (var instruction in node.Instructions)
        {
            if (instruction.Label is not null)
            {
                if (!labels.TryAdd(instruction.Label, instructions.Count))
                {
                    node.AddError($"Duplicate IL label '{instruction.Label}'");
                }

                continue;
            }

            if (instruction.Opcode is not { } opcode)
            {
                continue;
            }

            sourceSpans[instructions.Count] = (instruction.Offset, instruction.End);
            var operand = instruction.Operand;
            if (instruction.Prefix is { } prefixOpcode)
            {
                if (prefixOpcode is ILCode.Constrained_ or ILCode.Unaligned_)
                {
                    var (prefixOperand, remainder) = SplitPrefixOperand(instruction.Operand);
                    if (prefixOperand is null)
                    {
                        node.AddError($"Inline IL prefix '{IlOpcodeNames.MnemonicOf(prefixOpcode)}' needs an operand");
                        continue;
                    }

                    prefixOperands[instructions.Count] = prefixOperand;
                    operand = remainder;
                }

                instructions.Add(new ILInstruction(prefixOpcode,
                    prefixOpcode is ILCode.Constrained_ or ILCode.Unaligned_ ? new IlPrefixOperand() : null));
            }

            var mnemonic = IlOpcodeNames.MnemonicOf(opcode);

            if (opcode is ILCode.Ldarg_0 or ILCode.Ldarg_1 or ILCode.Ldarg_2 or ILCode.Ldarg_3
                or ILCode.Ldloc_0 or ILCode.Ldloc_1 or ILCode.Ldloc_2 or ILCode.Ldloc_3
                or ILCode.Stloc_0 or ILCode.Stloc_1 or ILCode.Stloc_2 or ILCode.Stloc_3
                && operand is not null)
            {
                node.AddError($"Inline IL instruction '{mnemonic}' has an implicit index and takes no operand");
                continue;
            }

            switch (opcode)
            {
                case ILCode.Ldarg_0 or ILCode.Ldarg_1 or ILCode.Ldarg_2 or ILCode.Ldarg_3:
                    EmitArgument(opcode, mnemonic[^1..]);
                    break;
                case ILCode.Ldloc_0 or ILCode.Ldloc_1 or ILCode.Ldloc_2 or ILCode.Ldloc_3:
                case ILCode.Stloc_0 or ILCode.Stloc_1 or ILCode.Stloc_2 or ILCode.Stloc_3:
                    EmitLocal(opcode, mnemonic[^1..]);
                    break;
                case ILCode.Ldarg or ILCode.Ldarga or ILCode.Starg
                    or ILCode.Ldarg_S or ILCode.Ldarga_S or ILCode.Starg_S:
                    EmitArgument(opcode, operand);
                    break;
                case ILCode.Ldloc or ILCode.Ldloca or ILCode.Stloc
                    or ILCode.Ldloc_S or ILCode.Ldloca_S or ILCode.Stloc_S:
                    EmitLocal(opcode, operand);
                    break;
                case ILCode.Ldc_I4_0 or ILCode.Ldc_I4_1 or ILCode.Ldc_I4_2 or ILCode.Ldc_I4_3
                    or ILCode.Ldc_I4_4 or ILCode.Ldc_I4_5 or ILCode.Ldc_I4_6 or ILCode.Ldc_I4_7
                    or ILCode.Ldc_I4_8 or ILCode.Ldc_I4_M1:
                    instructions.Add(new ILInstruction(opcode, null));
                    Push(PrimType.Int32);
                    break;
                case ILCode.Ldc_I4_S or ILCode.Ldc_I4:
                    if (!long.TryParse(operand, out var i4)
                        || (opcode == ILCode.Ldc_I4_S && i4 is < sbyte.MinValue or > sbyte.MaxValue)
                        || (opcode == ILCode.Ldc_I4 && i4 is < int.MinValue or > int.MaxValue))
                    {
                        node.AddError($"Inline IL instruction '{mnemonic}' needs an integer operand in range");
                        break;
                    }

                    instructions.Add(new ILInstruction(opcode, opcode == ILCode.Ldc_I4_S ? (object)(sbyte)i4 : (int)i4));
                    Push(PrimType.Int32);
                    break;
                case ILCode.Ldc_I8:
                    if (!long.TryParse(operand, out var i8))
                    {
                        node.AddError($"Inline IL instruction '{mnemonic}' needs an integer operand");
                        break;
                    }

                    instructions.Add(new ILInstruction(opcode, i8));
                    Push(PrimType.Int64);
                    break;
                case ILCode.Ldc_R4:
                    if (!double.TryParse(operand, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var r4))
                    {
                        node.AddError($"Inline IL instruction '{mnemonic}' needs a float operand");
                        break;
                    }

                    instructions.Add(new ILInstruction(opcode, (float)r4));
                    Push(PrimType.Single);
                    break;
                case ILCode.Ldc_R8:
                    if (!double.TryParse(operand, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var r8))
                    {
                        node.AddError($"Inline IL instruction '{mnemonic}' needs a float operand");
                        break;
                    }

                    instructions.Add(new ILInstruction(opcode, r8));
                    Push(PrimType.Double);
                    break;
                case ILCode.Ldnull:
                    instructions.Add(new ILInstruction(opcode, null));
                    Push(PrimType.Object);
                    break;
                case ILCode.Ldstr:
                    if (operand is null || operand.Length < 2 || operand[0] != '"' || operand[^1] != '"')
                    {
                        node.AddError("Inline IL instruction 'ldstr' needs a quoted string operand");
                        break;
                    }
                    instructions.Add(new ILInstruction(opcode, Unquote(operand)));
                    Push(PrimType.String);
                    break;
                case ILCode.Ret:
                    instructions.Add(new ILInstruction(opcode, null));
                    terminated = true;
                    terminator = IlTerminatorKind.Return;
                    if (node.IsTypedExpression)
                    {
                        // A typed block that returns never yields its value.
                        stack.Clear();
                    }
                    else if (context.Method.ReturnType.Kind != PrimType.Void.Kind)
                    {
                        var actual = Pop(new ILInstruction(opcode, null));
                        if (actual != PrimType.Void && actual.ToString() != context.Method.ReturnType.ToString())
                        {
                            node.AddError(
                                $"Inline IL 'ret' returns '{actual}' but the method returns '{context.Method.ReturnType}'");
                        }
                    }
                    else if (stack.Count != 0)
                    {
                        node.AddError("Inline IL 'ret' in a void method needs an empty stack");
                        stack.Clear();
                    }

                    break;
                case ILCode.Throw:
                    instructions.Add(new ILInstruction(opcode, null));
                    Pop(new ILInstruction(opcode, null));
                    terminated = true;
                    terminator = IlTerminatorKind.Throw;
                    break;
                case ILCode.Nop:
                    instructions.Add(new ILInstruction(opcode, null));
                    break;
                case ILCode.Pop:
                    instructions.Add(new ILInstruction(opcode, null));
                    Pop(new ILInstruction(opcode, null));
                    break;
                case ILCode.Dup:
                    instructions.Add(new ILInstruction(opcode, null));
                    if (stack.Count == 0)
                    {
                        node.AddError("Inline IL instruction 'dup' needs a value on the stack");
                    }
                    else
                    {
                        Push(stack[^1]);
                    }

                    break;
                case ILCode.Br or ILCode.Br_S or ILCode.Brtrue or ILCode.Brtrue_S or ILCode.Brfalse or ILCode.Brfalse_S
                    or ILCode.Beq or ILCode.Beq_S or ILCode.Bge or ILCode.Bge_S or ILCode.Bgt or ILCode.Bgt_S
                    or ILCode.Ble or ILCode.Ble_S or ILCode.Blt or ILCode.Blt_S
                    or ILCode.Bne_Un or ILCode.Bne_Un_S or ILCode.Bge_Un or ILCode.Bge_Un_S
                    or ILCode.Bgt_Un or ILCode.Bgt_Un_S or ILCode.Ble_Un or ILCode.Ble_Un_S
                    or ILCode.Blt_Un or ILCode.Blt_Un_S or ILCode.Leave or ILCode.Leave_S:
                    if (string.IsNullOrWhiteSpace(operand))
                    {
                        node.AddError($"Inline IL instruction '{mnemonic}' needs a label operand");
                        break;
                    }

                    instructions.Add(new ILInstruction(opcode, new IlLabelOperand(operand.Trim())));
                    // Conditional branches pop one value (brtrue/brfalse) or two (comparisons); br/leave pop none.
                    for (var i = 0; i < BranchPops(opcode); i++)
                    {
                        Pop(new ILInstruction(opcode, null));
                    }

                    if (opcode is ILCode.Br or ILCode.Br_S or ILCode.Leave or ILCode.Leave_S)
                    {
                        terminated = true;
                    }

                    break;
                case ILCode.Call or ILCode.Callvirt or ILCode.Newobj:
                    EmitCall(node, context, instructions, opcode, operand, stack, Pop, Push);
                    break;
                case ILCode.Ldfld or ILCode.Ldflda or ILCode.Stfld or ILCode.Ldsfld or ILCode.Ldsflda or ILCode.Stsfld:
                    EmitField(node, context, instructions, opcode, operand, stack, Pop, Push);
                    break;
                case ILCode.Box or ILCode.Unbox_Any or ILCode.Castclass or ILCode.Isinst or ILCode.Sizeof
                    or ILCode.Newarr or ILCode.Initobj:
                    EmitTypeOp(node, context, instructions, opcode, operand, stack, Pop, Push);
                    break;
                case ILCode.Cpblk or ILCode.Initblk:
                    instructions.Add(new ILInstruction(opcode, null));
                    Pop(new ILInstruction(opcode, null));
                    Pop(new ILInstruction(opcode, null));
                    Pop(new ILInstruction(opcode, null));
                    break;
                case ILCode.Localloc:
                    instructions.Add(new ILInstruction(opcode, null));
                    Pop(new ILInstruction(opcode, null));
                    Push(PrimType.Byte.CreatePointer());
                    break;
                case ILCode.Ldlen:
                    instructions.Add(new ILInstruction(opcode, null));
                    Pop(new ILInstruction(opcode, null));
                    Push(PrimType.Int32);
                    break;
                default:
                    if (IsBinaryArithmetic(opcode))
                    {
                        instructions.Add(new ILInstruction(opcode, null));
                        var right = Pop(new ILInstruction(opcode, null));
                        var left = Pop(new ILInstruction(opcode, null));
                        Push(ResultTypeOf(opcode, left, right));
                    }
                    else if (IsUnaryArithmetic(opcode))
                    {
                        instructions.Add(new ILInstruction(opcode, null));
                        Push(Pop(new ILInstruction(opcode, null)));
                    }
                    else if (IsConversion(opcode))
                    {
                        instructions.Add(new ILInstruction(opcode, null));
                        Pop(new ILInstruction(opcode, null));
                        Push(ConversionResult(opcode));
                    }
                    else if (IsCompare(opcode))
                    {
                        instructions.Add(new ILInstruction(opcode, null));
                        Pop(new ILInstruction(opcode, null));
                        Pop(new ILInstruction(opcode, null));
                        Push(PrimType.Int32);
                    }
                    else if (opcode == ILCode.Switch)
                    {
                        instructions.Add(new ILInstruction(opcode, new IlSwitchOperand(ParseSwitchLabels(operand))));
                        Pop(new ILInstruction(opcode, null));
                    }
                    else
                    {
                        node.AddError($"Inline IL opcode '{instruction.Mnemonic}' is not supported yet");
                    }

                    break;
            }
        }

        // Every branch target must be a label declared in this block.
        foreach (var pending in instructions)
        {
            if (pending.Operand is IlLabelOperand label)
            {
                if (!labels.ContainsKey(label.Label))
                {
                    node.AddError($"Inline IL label '{label.Label}' was not declared in this block");
                }
            }
            else if (pending.Operand is IlSwitchOperand switchOperand)
            {
                foreach (var target in switchOperand.Labels)
                {
                    if (!labels.ContainsKey(target))
                    {
                        node.AddError($"Inline IL label '{target}' was not declared in this block");
                    }
                }
            }
        }

        var resultType = node.ResultType is not null
            ? Utils.GetTypeFromNode(node.ResultType, context.Method.Definition.DeclaringType, node.ResultType)
            : null;

        if (node.IsTypedExpression)
        {
            if (!terminated && stack.Count != 1)
            {
                node.AddError(
                    $"Inline IL expression must leave exactly one value on the stack, but leaves {stack.Count}");
            }
            else if (!terminated && resultType is not null
                     && stack[0].ToString() != resultType.ToString())
            {
                node.AddError(
                    $"Inline IL expression leaves '{stack[0]}' but the declared result type is '{resultType}'");
            }
        }
        else if (!terminated && stack.Count != 0)
        {
            node.AddError($"Inline IL block leaves {stack.Count} value(s) on the stack at the end of the block");
        }

        LocalSlot? storeLocal = null;
        Value? placeholder = null;
        if (node.IsTypedExpression && resultType is not null)
        {
            storeLocal = context.Method.Body!.CreateVar(resultType, "__il_result", false, false);
        }

        var plan = new IlSplicePlan(node, instructions, labels, prefixOperands, storeLocal, Math.Max(1, maxStack), sourceSpans);
        if (!Mappings.PendingIl.TryGetValue(context.Method.Definition, out var plans))
        {
            plans = [];
            Mappings.PendingIl[context.Method.Definition] = plans;
        }

        plans.Add(plan);

        // The first nop marks where to insert the raw instructions. The second marks the continuation, which
        // can be located elsewhere in the generated IL and is reached by the entry block's existing branch.
        var entryBlock = context.Builder.Block;
        var continueBlock = context.Builder.Method.CreateBlock();
        continueBlock.SetName("il_continue");

        context.Builder.Emit(new Cilica.IR.CilIntrinsic.Nop());
        if (!BodyCompilation.IsTerminated(entryBlock))
        {
            entryBlock.SetBranch(continueBlock);
        }

        context.Builder.SetPosition(continueBlock);
        if (node.IsTypedExpression && resultType is not null && storeLocal is not null)
        {
            // The raw block leaves its value on the stack; this store is the splice anchor that consumes it.
            context.Builder.Emit(new Cilica.IR.CilIntrinsic.Nop());
            context.Builder.CreateStore(storeLocal, context.Builder.CreateDefaultOf(resultType), resultType,
                PointerFlags.None);
            placeholder = context.Builder.CreateLoad(storeLocal, resultType, PointerFlags.None);
        }
        else
        {
            context.Builder.Emit(new Cilica.IR.CilIntrinsic.Nop());
            if (terminator is IlTerminatorKind.Return or IlTerminatorKind.Throw)
            {
                // Unreachable after a raw `ret`/`throw`; sealed so the block terminates. Following statements
                // (if any) continue in a fresh block, which the end of the body terminates as usual.
                var returnType = context.Method.ReturnType;
                context.Builder.CreateReturn(
                    returnType.Kind == PrimType.Void.Kind ? null : context.Builder.CreateDefaultOf(returnType));
                if (HasFollowingSibling(node))
                {
                    context.Builder.SetPosition(context.Builder.Method.CreateBlock());
                }
            }
        }

        return placeholder;

        static Value DefaultOf(IlStatement n, BodyCompilation c)
        {
            var t = n.ResultType is not null
                ? Utils.GetTypeFromNode(n.ResultType, c.Method.Definition.DeclaringType, n.ResultType)
                : PrimType.Void;
            return c.Builder.CreateDefaultOf(t ?? PrimType.Void);
        }

        static bool HasFollowingSibling(IlStatement n) =>
            n.Parent is Block parent && parent.Children.Count > 0
            && !ReferenceEquals(parent.Children.Last(), n);
    }

    private static string Unquote(string operand)
    {
        var text = operand.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            text = text[1..^1];
        }

        return text.Replace("\\n", "\n", StringComparison.Ordinal)
            .Replace("\\t", "\t", StringComparison.Ordinal)
            .Replace("\\\"", "\"", StringComparison.Ordinal)
            .Replace("\\\\", "\\", StringComparison.Ordinal);
    }

    private static bool IsBinaryArithmetic(ILCode opcode) => opcode.ToString() is
        "Add" or "Sub" or "Mul" or "Div" or "Div_Un" or "Rem" or "Rem_Un" or "And" or "Or" or "Xor"
        or "Shl" or "Shr" or "Shr_Un";

    private static bool IsUnaryArithmetic(ILCode opcode) => opcode.ToString() is "Neg" or "Not";

    private static IReadOnlyList<string> ParseSwitchLabels(string? operand)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            return [];
        }

        return operand.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool IsConversion(ILCode opcode) => opcode.ToString().StartsWith("Conv_", StringComparison.Ordinal);

    private static bool IsCompare(ILCode opcode) => opcode.ToString() is
        "Ceq" or "Cgt" or "Cgt_Un" or "Clt" or "Clt_Un";

    private static TypeDesc ResultTypeOf(ILCode opcode, TypeDesc left, TypeDesc right)
    {
        var name = opcode.ToString();
        if (name is "Neg" or "Not")
        {
            return left;
        }

        return left.Kind == right.Kind ? left : PrimType.Int32;
    }

    private static TypeDesc ConversionResult(ILCode opcode) => opcode.ToString() switch
    {
        "Conv_I1" => PrimType.SByte,
        "Conv_I2" => PrimType.Int16,
        "Conv_I4" => PrimType.Int32,
        "Conv_I8" => PrimType.Int64,
        "Conv_U1" => PrimType.Byte,
        "Conv_U2" => PrimType.UInt16,
        "Conv_U4" => PrimType.UInt32,
        "Conv_U8" => PrimType.UInt64,
        "Conv_R4" => PrimType.Single,
        "Conv_R8" => PrimType.Double,
        "Conv_R_Un" => PrimType.Double,
        "Conv_I" => PrimType.IntPtr,
        "Conv_U" => PrimType.UIntPtr,
        _ => PrimType.Int32
    };

    private static IReadOnlyList<MethodDesc> MethodsOf(TypeDesc type) =>
        type is TypeDefOrSpec declared
            ? declared is TypeSpec spec ? spec.Methods : declared.Definition.Methods
            : [];

    private static void EmitCall(IlStatement node, BodyCompilation context, List<ILInstruction> instructions,
        ILCode opcode, string? operand, List<TypeDesc> stack,
        Func<ILInstruction, TypeDesc> pop, Action<TypeDesc> push)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            node.AddError($"Inline IL instruction '{opcode}' needs a member operand");
            return;
        }

        var (member, type) = ResolveMember(node, context, operand.Trim(), opcode, stack);
        if (member is null)
        {
            return;
        }

        var paramCount = 0;
        var isConstructor = opcode == ILCode.Newobj;
        if (member is MethodDesc method)
        {
            paramCount = method.ParamSig.Count;
        }

        // `newobj` pops only the explicit arguments; the new object is created by the instruction itself. Other
        // instance calls also pop the receiver, which is already the first bound parameter.
        var total = isConstructor ? Math.Max(0, paramCount - 1) : paramCount;
        for (var i = 0; i < total; i++)
        {
            _ = pop(new ILInstruction(opcode, null));
        }

        instructions.Add(new ILInstruction(opcode, member));
        if (isConstructor)
        {
            push(type!);
        }
        else if (member is MethodDesc m && m.ReturnType.Kind != PrimType.Void.Kind)
        {
            push(m.ReturnType);
        }
        else if (member is not MethodDesc)
        {
            push(type!);
        }
    }

    private static void EmitField(IlStatement node, BodyCompilation context, List<ILInstruction> instructions,
        ILCode opcode, string? operand, List<TypeDesc> stack,
        Func<ILInstruction, TypeDesc> pop, Action<TypeDesc> push)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            node.AddError($"Inline IL instruction '{opcode}' needs a field operand");
            return;
        }

        var (field, type) = ResolveField(node, context, operand.Trim());
        if (field is null)
        {
            return;
        }

        var isStaticStore = opcode is ILCode.Stsfld;
        var isStore = opcode is ILCode.Stfld or ILCode.Stsfld;
        instructions.Add(new ILInstruction(opcode, field));
        if (isStore)
        {
            _ = pop(new ILInstruction(opcode, null));
            if (!isStaticStore)
            {
                _ = pop(new ILInstruction(opcode, null));
            }
        }
        else
        {
            if (!field.IsStatic)
            {
                _ = pop(new ILInstruction(opcode, null));
            }

            push(opcode == ILCode.Ldflda || opcode == ILCode.Ldsflda ? field.Type.CreatePointer() : field.Type);
        }

        _ = type;
    }

    private static void EmitTypeOp(IlStatement node, BodyCompilation context, List<ILInstruction> instructions,
        ILCode opcode, string? operand, List<TypeDesc> stack,
        Func<ILInstruction, TypeDesc> pop, Action<TypeDesc> push)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            node.AddError($"Inline IL instruction '{opcode}' needs a type operand");
            return;
        }

        var type = ResolveTypeText(node, context, operand.Trim());
        if (type is null)
        {
            return;
        }

        instructions.Add(new ILInstruction(opcode, type));
        switch (opcode)
        {
            case ILCode.Box:
                _ = pop(new ILInstruction(opcode, null));
                push(PrimType.Object);
                break;
            case ILCode.Unbox_Any:
                _ = pop(new ILInstruction(opcode, null));
                push(type);
                break;
            case ILCode.Castclass:
                _ = pop(new ILInstruction(opcode, null));
                push(type);
                break;
            case ILCode.Isinst:
                _ = pop(new ILInstruction(opcode, null));
                push(type);
                break;
            case ILCode.Sizeof:
                push(PrimType.Int32);
                break;
            case ILCode.Newarr:
                _ = pop(new ILInstruction(opcode, null));
                push(type.CreateArray());
                break;
            case ILCode.Initobj:
                _ = pop(new ILInstruction(opcode, null));
                break;
        }
    }

    private static TypeDesc? ResolveTypeText(IlStatement node, BodyCompilation context, string operand)
    {
        var text = operand.Trim();
        var isArray = text.EndsWith("[]", StringComparison.Ordinal);
        if (isArray)
        {
            text = text[..^2].Trim();
        }

        var resolved = Utils.TryGetTypeFromNode(TypeNameOf(text),
                context.Method.Definition.DeclaringType, node)
            ?? Utils.TryGetTypeFromNode(new SimpleTypeName(text.Split('.').Last()),
                context.Method.Definition.DeclaringType, node);

        if (resolved is null)
        {
            node.AddError($"Inline IL type '{operand}' was not found");
            return null;
        }

        return isArray ? resolved.CreateArray() : resolved;
    }

    // A dotted type text (`System.Numerics.BigInteger`) becomes a qualified type name; a plain name stays simple.
    private static TypeName TypeNameOf(string text)
    {
        var parts = text.Split('.');
        if (parts.Length == 1)
        {
            return new SimpleTypeName(parts[0]);
        }

        AstNode current = new Identifier(parts[0]);
        for (var i = 1; i < parts.Length; i++)
        {
            current = new BinaryOperatorExpression(".", current, new Identifier(parts[i]));
        }

        return new QualifiedTypeName((BinaryOperatorExpression)current);
    }

    // An explicit signature wins; otherwise stack types can disambiguate overloaded names.
    private static (MethodDesc? Member, TypeDesc? Type) ResolveMember(IlStatement node, BodyCompilation context,
        string operand, ILCode opcode, IReadOnlyList<TypeDesc> stack)
    {
        var constructor = opcode == ILCode.Newobj;
        var separator = operand.LastIndexOf("::", StringComparison.Ordinal);
        if (separator < 0)
        {
            node.AddError($"Inline IL member operand '{operand}' must look like 'Type::Name'");
            return (null, null);
        }

        var typeText = operand[..separator].Trim();
        var rest = operand[(separator + 2)..].Trim();
        var signature = (List<TypeDesc>?)null;
        var memberName = rest;
        var openParen = rest.IndexOf('(');
        if (openParen >= 0)
        {
            memberName = rest[..openParen].Trim();
            if (!rest.EndsWith(')'))
            {
                node.AddError($"Inline IL member signature '{operand}' is missing its closing ')'");
                return (null, null);
            }
            var inside = rest[(openParen + 1)..^1].Trim();
            signature = [];
            if (inside.Length > 0)
            {
                foreach (var part in inside.Split(','))
                {
                    var resolved = ResolveTypeText(node, context, part.Trim());
                    if (resolved is null)
                    {
                        return (null, null);
                    }

                    signature.Add(resolved);
                }
            }
        }

        var type = ResolveTypeText(node, context, typeText);
        if (type is null)
        {
            return (null, null);
        }

        if (constructor)
        {
            memberName = ".ctor";
        }

        var candidates = MethodsOf(type).Where(m => m.Name == memberName
            && (opcode != ILCode.Callvirt || !m.IsStatic)).ToList();
        if (signature is not null)
        {
            // Compare by display name: the same type can arrive as different `TypeDesc` instances (for example the
            // imported `System.Int32` of a constructor parameter and the primitive `i32` written here). The first
            // bound parameter is the receiver (`this`), so it is not part of the written signature.
            var expected = signature.Select(type => type.ToString()).ToList();
            candidates = candidates.Where(m =>
            {
                var parameters = m.ParamSig.Select(param => param.Type.ToString()).ToList();
                if (!m.IsStatic && parameters.Count > 0)
                {
                    parameters.RemoveAt(0);
                }

                return parameters.SequenceEqual(expected);
            }).ToList();
        }

        if (signature is null && candidates.Count > 1)
        {
            var matches = candidates.Where(method =>
            {
                var receiver = !method.IsStatic && !constructor ? 1 : 0;
                var parameters = method.ParamSig.Skip(method.IsStatic ? 0 : 1).ToArray();
                if (stack.Count < parameters.Length + receiver)
                    return false;

                var firstArgument = stack.Count - parameters.Length;
                return parameters.Select((parameter, index) =>
                    parameter.Type.ToString() == stack[firstArgument + index].ToString()).All(match => match);
            }).ToList();
            if (matches.Count > 0)
                candidates = matches;
        }

        if (candidates.Count == 0)
        {
            node.AddError($"Inline IL member '{operand}' was not found on type '{typeText}'");
            return (null, type);
        }

        if (candidates.Count > 1)
        {
            node.AddError(
                $"Inline IL member '{operand}' is ambiguous; write an explicit signature such as '{typeText}::{memberName}(...) with parameter types'");
            return (null, type);
        }

        return (candidates[0], type);
    }

    private static (FieldDesc? Field, TypeDesc? Type) ResolveField(IlStatement node, BodyCompilation context, string operand)
    {
        var separator = operand.LastIndexOf("::", StringComparison.Ordinal);
        if (separator < 0)
        {
            node.AddError($"Inline IL field operand '{operand}' must look like 'Type::Name'");
            return (null, null);
        }

        var typeText = operand[..separator].Trim();
        var fieldName = operand[(separator + 2)..].Trim();
        var type = ResolveTypeText(node, context, typeText);
        if (type is null)
        {
            return (null, null);
        }

        IReadOnlyList<FieldDesc> fields = type is TypeSpec spec ? spec.Fields
            : type is TypeDefOrSpec declared ? declared.Definition.Fields
            : [];
        var field = fields.FirstOrDefault(f => f.Name == fieldName);
        if (field is null)
        {
            node.AddError($"Inline IL field '{operand}' was not found on type '{typeText}'");
            return (null, type);
        }

        return (field, type);
    }
}

// Placeholder operands replaced when the splice is assembled: a local slot (its index comes from the generated
// locals) and a label name (its offset comes from the final layout).
public sealed record IlLocalOperand(LocalSlot Slot);

public sealed record IlLabelOperand(string Label);

public sealed record IlSwitchOperand(IReadOnlyList<string> Labels);

public sealed record IlPrefixOperand();
