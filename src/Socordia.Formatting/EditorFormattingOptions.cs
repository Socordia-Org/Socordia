namespace Socordia.Formatting;

// The kinds of block whose opening brace can be placed on a line of its own.
[Flags]
public enum BraceLines
{
    None = 0,
    Types = 1,
    Functions = 2,
    ControlBlocks = 4,
    All = Types | Functions | ControlBlocks
}

// What happens to one kind of space: left as written, added, or removed.
public enum SpacingMode
{
    Ignore,
    Insert,
    Remove
}

// What happens to a block written on one line: left as written, split over three lines, or joined into one line.
public enum SingleLineBlockMode
{
    Ignore,
    Expand,
    Collapse
}

// The formatting settings of a file, read from its .editorconfig. The defaults are the formatter's built-in style, so a
// file without an .editorconfig is formatted as before.
public sealed record EditorFormattingOptions
{
    public static readonly EditorFormattingOptions Default = new();

    public string IndentUnit { get; init; } = "    ";
    public bool TrimTrailingWhitespace { get; init; } = true;
    public string NewLine { get; init; } = "\n";
    public bool InsertFinalNewline { get; init; }
    public BraceLines NewLineBeforeOpenBrace { get; init; } = BraceLines.None;
    public bool SpaceAroundOperators { get; init; }

    // Null means no limit: any number of empty lines in a row is kept.
    public int? MaxEmptyLines { get; init; }
    public SpacingMode SpaceAfterComma { get; init; }
    public SpacingMode SpaceInsideParens { get; init; }
    public SpacingMode SpaceAfterKeyword { get; init; }
    public SpacingMode SpaceBeforeCallParen { get; init; }
    public bool CollapseSpaces { get; init; }
    public bool BlankLineBetweenDeclarations { get; init; }
    public bool BlankLineAfterBlockHeader { get; init; }
    public SingleLineBlockMode SingleLineBlocks { get; init; }
    public bool IndentCaseLabels { get; init; }
    public SpacingMode SpaceAroundColon { get; init; }

    // Null means no limit: lines are never broken.
    public int? MaxLineLength { get; init; }
    public bool AlignAssignments { get; init; }
    public bool SortImportsOnSave { get; init; }

    public const string BraceKey = "socordia_new_line_before_open_brace";
    public const string OperatorSpaceKey = "socordia_space_around_operators";
    public const string MaxEmptyLinesKey = "socordia_max_empty_lines";
    public const string SpaceAfterCommaKey = "socordia_space_after_comma";
    public const string SpaceInsideParensKey = "socordia_space_inside_parens";
    public const string SpaceAfterKeywordKey = "socordia_space_after_keyword";
    public const string SpaceBeforeCallParenKey = "socordia_space_before_call_paren";
    public const string CollapseSpacesKey = "socordia_collapse_spaces";
    public const string BlankLineBetweenDeclarationsKey = "socordia_blank_line_between_declarations";
    public const string BlankLineAfterBlockHeaderKey = "socordia_blank_line_after_block_header";
    public const string SingleLineBlocksKey = "socordia_single_line_blocks";
    public const string IndentCaseLabelsKey = "socordia_indent_case_labels";
    public const string SpaceAroundColonKey = "socordia_space_around_colon";
    public const string MaxLineLengthKey = "socordia_max_line_length";
    public const string AlignAssignmentsKey = "socordia_align_assignments";
    public const string SortImportsOnSaveKey = "socordia_sort_imports_on_save";

    // Reads the standard editorconfig keys and the Socordia keys. An unknown or malformed value keeps the default.
    public static EditorFormattingOptions From(IReadOnlyDictionary<string, string> values)
    {
        var indentUnit = Default.IndentUnit;
        var indentStyle = Value(values, "indent_style");
        var indentSize = Value(values, "indent_size");
        var tabWidth = Value(values, "tab_width");

        if (string.Equals(indentStyle, "tab", StringComparison.OrdinalIgnoreCase))
            indentUnit = "\t";
        else if (string.Equals(indentStyle, "space", StringComparison.OrdinalIgnoreCase)
                 && ParseWidth(indentSize ?? tabWidth) is { } spaces)
            indentUnit = new string(' ', spaces);

        var newLine = Default.NewLine;
        var eol = Value(values, "end_of_line");
        if (string.Equals(eol, "crlf", StringComparison.OrdinalIgnoreCase))
            newLine = "\r\n";
        else if (string.Equals(eol, "lf", StringComparison.OrdinalIgnoreCase))
            newLine = "\n";

        return Default with
        {
            IndentUnit = indentUnit,
            TrimTrailingWhitespace = Flag(values, "trim_trailing_whitespace", Default.TrimTrailingWhitespace),
            NewLine = newLine,
            InsertFinalNewline = Flag(values, "insert_final_newline", Default.InsertFinalNewline),
            NewLineBeforeOpenBrace = ParseBraceLines(Value(values, BraceKey)),
            SpaceAroundOperators = Flag(values, OperatorSpaceKey, Default.SpaceAroundOperators),
            MaxEmptyLines = Limit(values, MaxEmptyLinesKey, 0),
            SpaceAfterComma = Mode(values, SpaceAfterCommaKey),
            SpaceInsideParens = Mode(values, SpaceInsideParensKey),
            SpaceAfterKeyword = Mode(values, SpaceAfterKeywordKey),
            SpaceBeforeCallParen = Mode(values, SpaceBeforeCallParenKey),
            CollapseSpaces = Flag(values, CollapseSpacesKey, Default.CollapseSpaces),
            BlankLineBetweenDeclarations = Flag(values, BlankLineBetweenDeclarationsKey, Default.BlankLineBetweenDeclarations),
            BlankLineAfterBlockHeader = Flag(values, BlankLineAfterBlockHeaderKey, Default.BlankLineAfterBlockHeader),
            SingleLineBlocks = SingleLine(values, SingleLineBlocksKey),
            IndentCaseLabels = Flag(values, IndentCaseLabelsKey, Default.IndentCaseLabels),
            SpaceAroundColon = Mode(values, SpaceAroundColonKey),
            MaxLineLength = Limit(values, MaxLineLengthKey, 1),
            AlignAssignments = Flag(values, AlignAssignmentsKey, Default.AlignAssignments),
            SortImportsOnSave = Flag(values, SortImportsOnSaveKey, Default.SortImportsOnSave)
        };
    }

    // `none` (the default), `all`, or a comma list of categories. Unknown names are ignored.
    public static BraceLines ParseBraceLines(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return BraceLines.None;

        if (string.Equals(raw, "all", StringComparison.OrdinalIgnoreCase))
            return BraceLines.All;

        var result = BraceLines.None;
        foreach (var part in raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            result |= part.ToLowerInvariant() switch
            {
                "types" => BraceLines.Types,
                "functions" => BraceLines.Functions,
                "control_blocks" => BraceLines.ControlBlocks,
                _ => BraceLines.None
            };
        }

        return result;
    }

    private static string? Value(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) ? value.Trim() : null;

    private static bool Flag(IReadOnlyDictionary<string, string> values, string key, bool fallback) =>
        bool.TryParse(Value(values, key), out var parsed) ? parsed : fallback;

    private static SpacingMode Mode(IReadOnlyDictionary<string, string> values, string key) =>
        Value(values, key)?.ToLowerInvariant() switch
        {
            "insert" => SpacingMode.Insert,
            "remove" => SpacingMode.Remove,
            _ => SpacingMode.Ignore
        };

    private static SingleLineBlockMode SingleLine(IReadOnlyDictionary<string, string> values, string key) =>
        Value(values, key)?.ToLowerInvariant() switch
        {
            "expand" => SingleLineBlockMode.Expand,
            "collapse" => SingleLineBlockMode.Collapse,
            _ => SingleLineBlockMode.Ignore
        };

    // A whole number at or above the minimum, or null for `unlimited` and anything else.
    private static int? Limit(IReadOnlyDictionary<string, string> values, string key, int minimum) =>
        int.TryParse(Value(values, key), out var number) && number >= minimum ? number : null;

    private static int? ParseWidth(string? raw) =>
        int.TryParse(raw, out var width) && width is > 0 and <= 16 ? width : null;
}