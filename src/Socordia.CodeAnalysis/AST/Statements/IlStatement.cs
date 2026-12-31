using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Statements;

// One instruction inside an `il { ... }` block. The optional prefix is one of the CIL instruction prefixes written
// inline before the opcode, such as `Tail_` or `Volatile_`. The operand is the source text after the opcode, or
// null when the instruction takes none. A label line has `Opcode` null and only `Label` set.
public sealed record IlInstruction(ILCode? Prefix, ILCode? Opcode, string? Operand, string? Label, int Offset = 0, int End = 0,
    (int Start, int End)? OpcodeSpan = null, (int Start, int End)? PrefixSpan = null,
    (int Start, int End)? OperandSpan = null, (int Start, int End)? PrefixOperandSpan = null)
{
    // The mnemonic in CIL spelling, such as `ldarg.0` or `conv.u8`. For a label this is the empty string.
    public string Mnemonic => Opcode is { } opcode ? IlOpcodeNames.MnemonicOf(opcode) : "";

    // The full instruction as written, for diagnostics and for the LSP token record.
    public string Text => Prefix is null ? Mnemonic : $"{IlOpcodeNames.MnemonicOf(Prefix.Value)} {Mnemonic}";
}

// CIL spelling for `ILCode` values: `Ldarg_0` -> `ldarg.0`, `Conv_R_Un` -> `conv.r.un`, `Ldc_I4_M1` -> `ldc.i4.m1`.
public static class IlOpcodeNames
{
    public static string MnemonicOf(ILCode opcode)
    {
        var name = opcode.ToString();
        if (name.StartsWith("Prefix", StringComparison.Ordinal))
        {
            return "";
        }

        return name.Replace('_', '.').ToLowerInvariant();
    }

    private static readonly IReadOnlyDictionary<string, ILCode> Opcodes = Enum.GetValues<ILCode>()
        .Select(opcode => (Name: MnemonicOf(opcode), Opcode: opcode))
        .Where(item => item.Name.Length > 0 && !item.Name.EndsWith('.'))
        .DistinctBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(item => item.Name, item => item.Opcode, StringComparer.OrdinalIgnoreCase);

    public static ILCode? Parse(string mnemonic) => Opcodes.TryGetValue(mnemonic, out var opcode) ? opcode : null;
}

// A raw CIL block: `il { ... }` as a statement, or `il -> <Type> { ... }` as a typed expression. The block holds
// instructions only; labels appear as instructions with an operand and no opcode.
public class IlStatement : AstNode
{
    public IlStatement(TypeName? resultType, IReadOnlyList<IlInstruction> instructions)
    {
        if (resultType is not null)
        {
            Children.Add(resultType);
        }

        Properties.Set(nameof(Instructions), instructions);
    }

    // The type an `il -> <Type> { ... }` expression leaves on the stack, or null for a statement block.
    public TypeName? ResultType => Children.OfType<TypeName>().FirstOrDefault();

    public bool IsTypedExpression => ResultType is not null;

    public IReadOnlyList<IlInstruction> Instructions =>
        Properties.GetOrThrow<IReadOnlyList<IlInstruction>>(nameof(Instructions));
}
