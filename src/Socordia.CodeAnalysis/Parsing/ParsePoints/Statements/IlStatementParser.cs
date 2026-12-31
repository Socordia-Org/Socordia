using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

// `il { ... }` is a raw CIL block; `il -> Type { ... }` is its typed-expression form. The parser reads one
// instruction per line from the source text, using the source document, so opcodes, labels and prefixes stay
// ordinary tokens for the LSP.
public sealed class IlStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        // The dispatcher has already consumed the `il` keyword; `Prev` is that token.
        var keyword = iterator.Prev;
        TypeName? resultType = null;

        if (iterator.ConsumeIfMatch(TokenType.Arrow))
        {
            resultType = TypeNameParser.Parse(parser);
        }

        var open = iterator.Match(TokenType.OpenCurly);

        // The matching close brace (depth-aware, skipping strings through the token stream) ends the block; the
        // instructions are then read as raw source lines between the braces, so every opcode stays a token.
        var depth = 1;
        var closeStart = -1;
        var closeEnd = -1;
        for (var probe = 0; ; probe++)
        {
            var token = iterator.Peek(probe);
            if (token.Type == TokenType.EOF)
            {
                break;
            }

            if (token.Type == TokenType.OpenCurly)
            {
                depth++;
            }
            else if (token.Type == TokenType.CloseCurly && --depth == 0)
            {
                closeStart = token.Start;
                closeEnd = token.End;
                break;
            }
        }

        var innerEnd = closeStart >= 0 ? closeStart : parser.Document.Text.Length;
        var innerText = parser.Document.Text.Substring(open.End, Math.Max(0, innerEnd - open.End));

        // Consume the header, the body tokens and the closing brace, so the outer block continues after the il block.
        while (!iterator.IsMatch(TokenType.EOF) && (closeStart < 0 || iterator.Current.Start < closeStart))
        {
            iterator.NextToken();
        }

        if (closeStart >= 0)
        {
            iterator.Match(TokenType.CloseCurly);
        }

        var instructions = ParseInstructions(innerText, open.End, parser);
        ValidateLabels(instructions, parser);
        var node = new IlStatement(resultType, instructions)
        {
            Span = (keyword.Start, closeEnd >= 0 ? closeEnd : innerEnd)
        };

        return node;
    }

    private static void ValidateLabels(IReadOnlyList<IlInstruction> instructions, Parser parser)
    {
        var labels = instructions.Where(instruction => instruction.Label is not null)
            .Select(instruction => instruction.Label!).ToHashSet(StringComparer.Ordinal);
        foreach (var instruction in instructions)
        {
            if (instruction.Opcode is not { } opcode || instruction.OperandSpan is not { } span)
                continue;

            var name = instruction.Mnemonic;
            var targets = opcode == ILCode.Switch
                ? parser.Document.Text[span.Start..span.End].Split(',', StringSplitOptions.TrimEntries)
                : name.Split('.')[0] is "br" or "brtrue" or "brfalse" or "beq" or "bne" or "bge" or "bgt"
                    or "ble" or "blt" or "leave" ? [parser.Document.Text[span.Start..span.End]] : [];
            foreach (var target in targets)
            {
                if (target.Length > 0 && !labels.Contains(target))
                    Report(parser, $"Inline IL label '{target}' was not declared in this block", span.Start, span.End);
            }
        }
    }

    private static void Report(Parser parser, string message, int start, int end)
    {
        var source = parser.Document.Text.AsSpan(0, start);
        parser.AddError(message, parser.Document.SafePosition(start, end - start, source.Count('\n'),
            start - source.LastIndexOf('\n') - 1));
    }

    // Splits the block text into instructions, one per non-empty line. A trailing `;` is ignored, and several
    // instructions may share a line when separated by `;` outside strings. A `name:` at the start of a segment is
    // a label; a label may be followed by an instruction on the same line.
    private static List<IlInstruction> ParseInstructions(string innerText, int baseOffset, Parser parser)
    {
        var instructions = new List<IlInstruction>();
        var lines = innerText.Split('\n');
        var offset = baseOffset;

        foreach (var rawLine in lines)
        {
            foreach (var (segment, segmentOffset) in SplitSegments(rawLine, offset))
            {
                ParseSegment(segment, segmentOffset, parser, instructions);
            }

            offset += rawLine.Length + 1;
        }

        return instructions;
    }

    private static IEnumerable<(string Segment, int Offset)> SplitSegments(string line, int lineOffset)
    {
        var start = 0;
        var inString = false;
        var escaped = false;
        for (var i = 0; i <= line.Length; i++)
        {
            if (i < line.Length)
            {
                var c = line[i];
                if (inString)
                {
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (c == '\\')
                    {
                        escaped = true;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                    continue;
                }

                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/')
                {
                    line = line[..i];
                }
                else if (c != ';')
                {
                    continue;
                }
            }

            var segment = line[start..i].Trim();
            if (segment.Length > 0)
            {
                var leading = line[start..i].Length - line[start..i].TrimStart().Length;
                yield return (segment, lineOffset + start + leading);
            }

            start = i + 1;
        }
    }

    private static void ParseSegment(string segment, int offset, Parser parser, List<IlInstruction> instructions)
    {
        var text = segment.Trim();

        // A leading label (`loop:`), alone or before an instruction (`loop: ldloc local`).
        var labelEnd = LabelPrefixEnd(text);
        if (labelEnd > 0)
        {
            instructions.Add(new IlInstruction(null, null, null, text[..(labelEnd - 1)].Trim(), offset, offset + labelEnd - 1));
            text = text[labelEnd..].TrimStart();
            if (text.Length == 0)
            {
                return;
            }
        }

        instructions.Add(ParseInstruction(text, offset + (segment.Length - text.Length), parser));
    }

    // The length just past `name:` when the segment starts with a label, else 0.
    private static int LabelPrefixEnd(string text)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0)
        {
            return 0;
        }

        var name = text[..colon];
        return name.All(c => char.IsLetterOrDigit(c) || c == '_') && name.Any(char.IsLetter)
            ? colon + 1
            : 0;
    }

    private static IlInstruction ParseInstruction(string text, int offset, Parser parser)
    {
        ILCode? prefix = null;
        (int Start, int End)? prefixSpan = null;
        (int Start, int End)? prefixOperandSpan = null;
        var rest = text;

        foreach (var (spelled, code) in Prefixes)
        {
            var dotted = spelled + ".";
            if (rest.StartsWith(dotted, StringComparison.OrdinalIgnoreCase)
                && (rest.Length == dotted.Length || char.IsWhiteSpace(rest[dotted.Length])))
            {
                prefix = code;
                prefixSpan = (offset, offset + dotted.Length);
                rest = rest[dotted.Length..].TrimStart();
                break;
            }
        }

        // `constrained. <type> <opcode>` and `unaligned. <alignment> <opcode>` carry a prefix operand between
        // the prefix and the opcode; it stays part of the operand text with the prefix marker below.
        string? prefixOperand = null;
        if (prefix is ILCode.Constrained_ or ILCode.Unaligned_)
        {
            var split = rest.IndexOfAny([' ', '\t']);
            if (split >= 0)
            {
                prefixOperand = rest[..split];
                var prefixOperandStart = offset + text.Length - rest.Length;
                prefixOperandSpan = (prefixOperandStart, prefixOperandStart + split);
                rest = rest[(split + 1)..].TrimStart();
            }
        }

        var splitAt = rest.IndexOfAny([' ', '\t']);
        var mnemonic = splitAt < 0 ? rest : rest[..splitAt];
        var operand = splitAt < 0 ? null : rest[(splitAt + 1)..].Trim();
        var opcode = IlOpcodeNames.Parse(mnemonic);
        var start = offset + text.Length - rest.Length;
        (int Start, int End)? operandSpan = operand is { Length: > 0 }
            ? (offset + text.Length - operand.Length, offset + text.Length) : null;

        if (opcode is null)
        {
            Report(parser, $"Unknown IL opcode '{mnemonic}'", start, start + mnemonic.Length);
        }

        if (prefixOperand is not null)
        {
            operand = prefixOperand + (operand is null ? "" : " " + operand);
        }

        return new IlInstruction(prefix, opcode, operand, null, offset, offset + text.Length,
            (start, start + mnemonic.Length), prefixSpan, operandSpan, prefixOperandSpan);
    }

    private static readonly (string Spelled, ILCode Opcode)[] Prefixes =
    [
        ("tail", ILCode.Tail_),
        ("volatile", ILCode.Volatile_),
        ("unaligned", ILCode.Unaligned_),
        ("constrained", ILCode.Constrained_),
        ("readonly", ILCode.Readonly_)
    ];
}
