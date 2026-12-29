using Socordia.CodeAnalysis.Core.Attributes;
using Socordia.CodeAnalysis.Parsing.Precedences;

namespace Socordia.CodeAnalysis.Parsing;

public enum TokenType
{
    Invalid,
    EOF,
    Identifier,
    StringLiteral,
    Number,
    HexNumber,
    BinNumber,
    CharLiteral,

    [Lexeme(".")] [BinaryOperatorInfo(BinaryOpPrecedences.Dot)]
    Dot,

    [Lexeme("::")] [BinaryOperatorInfo(BinaryOpPrecedences.FunctionCalls)]
    ColonColon,

    [BinaryOperatorInfo(BinaryOpPrecedences.DashedOps)] [Lexeme("+")]
    Plus,

    [BinaryOperatorInfo(BinaryOpPrecedences.Range)] [Lexeme("..")]
    RangeOperator,

    // The exclusive form of a range: `1..<4` counts 1, 2 and 3. The lexer prefers the longer lexeme, so `..<` is
    // never read as `..` followed by `<`.
    [BinaryOperatorInfo(BinaryOpPrecedences.Range)] [Lexeme("..<")]
    RangeUntilOperator,

    // A params parameter: `...values: f32`. Three dots, so the range `..` keeps its own token.
    [Lexeme("...")]
    Ellipsis,

    [PreUnaryOperatorInfo(UnaryOpPrecedences.Negate)] [BinaryOperatorInfo(BinaryOpPrecedences.DashedOps)] [Lexeme("-")]
    Minus,

    [Lexeme("&")]
    [PreUnaryOperatorInfo(UnaryOpPrecedences.Ampersand)]
    [BinaryOperatorInfo(BinaryOpPrecedences.Ampersand)]
    Ampersand,

    [Lexeme("|")] [BinaryOperatorInfo(BinaryOpPrecedences.Ampersand)]
    Pipe,

    [Lexeme("~")] [PreUnaryOperatorInfo(UnaryOpPrecedences.LogicalNot)]
    Tilde,

    [Lexeme("^")] [BinaryOperatorInfo(BinaryOpPrecedences.Hat)] [PreUnaryOperatorInfo(UnaryOpPrecedences.Hat)]
    Hat,

    [BinaryOperatorInfo(BinaryOpPrecedences.DottedOps)] [Lexeme("/")]
    Slash,

    [BinaryOperatorInfo(BinaryOpPrecedences.DottedOps)] [PreUnaryOperatorInfo(UnaryOpPrecedences.Hat)] [Lexeme("*")]
    Star,

    [PostUnaryOperatorInfo(UnaryOpPrecedences.Negate)] [Lexeme(".*")]
    DotAsterisk, // for namespace imports

    [BinaryOperatorInfo(BinaryOpPrecedences.Hat)] [Lexeme("**")]
    StarStar,

    [BinaryOperatorInfo(BinaryOpPrecedences.Percent)] [PostUnaryOperatorInfo(UnaryOpPrecedences.Literals)] [Lexeme("%")]
    Percent,

    [BinaryOperatorInfo(BinaryOpPrecedences.And)] [Lexeme("and")] [Lexeme("&&")]
    And,

    [BinaryOperatorInfo(BinaryOpPrecedences.Or)] [Lexeme("or")] [Lexeme("||")]
    Or,

    [PreUnaryOperatorInfo(UnaryOpPrecedences.LogicalNot)] [Lexeme("!")]
    Exclamation,

    [Lexeme("*=")]
    [Lexeme("/=")]
    [Lexeme("+=")]
    [Lexeme("-=")]
    [Lexeme("|=")]
    [Lexeme("&=")]
    [Lexeme("!!=")]
    [BinaryOperatorInfo(BinaryOpPrecedences.OperationShortcuts)]
    EqualsShortcutToken,

    [Lexeme("=")] [BinaryOperatorInfo(BinaryOpPrecedences.Equals)]
    EqualsToken,

    [Lexeme("<=")] [BinaryOperatorInfo(BinaryOpPrecedences.Comparisons)]
    LessThanEqual,

    [Lexeme("<")] [BinaryOperatorInfo(BinaryOpPrecedences.Comparisons)]
    LessThan,

    [Lexeme(">")] [BinaryOperatorInfo(BinaryOpPrecedences.Comparisons)]
    GreaterThan,

    [Lexeme(">=")] [BinaryOperatorInfo(BinaryOpPrecedences.Comparisons)]
    GreaterThanEqual,

    [Lexeme(":")] Colon,

    [Lexeme("(")] OpenParen,

    [Lexeme(")")] CloseParen,

    [Lexeme("{")] OpenCurly,

    [Lexeme("}")] CloseCurly,

    [Lexeme("->")] Arrow,

    [Lexeme("=>")] GoesTo,

    [Lexeme("|>")] [BinaryOperatorInfo(BinaryOpPrecedences.PipeOperator)]
    PipeOperator,

    [Lexeme(",")] Comma,

    [Lexeme("$")] [PreUnaryOperatorInfo(UnaryOpPrecedences.Dollar)]
    Dollar,

    [Lexeme("?")] [PostUnaryOperatorInfo(UnaryOpPrecedences.Negate)]
    Questionmark,

    [Lexeme("==")] [BinaryOperatorInfo(BinaryOpPrecedences.EqualsEquals)]
    EqualsEquals,

    [Lexeme("!=")] [BinaryOperatorInfo(BinaryOpPrecedences.EqualsEquals)]
    NotEquals,

    [Lexeme("~==")] [BinaryOperatorInfo(BinaryOpPrecedences.EqualsEquals)]
    ApproxEquals,

    [Lexeme("<->")] [BinaryOperatorInfo(BinaryOpPrecedences.SwapOperator)]
    SwapOperator,

    [Lexeme("_")] Underscore,

    [Lexeme(";")] Semicolon,

    [Lexeme("[")] OpenSquare,

    [Lexeme("]")] CloseSquare,

    [Lexeme("@")] At,

    // Starts a macro call: `#name(args)`. `@` is reserved for attributes.
    [Lexeme("#")] Hash,

    [Lexeme("as")] [BinaryOperatorInfo(BinaryOpPrecedences.Casting)]
    As,

    [Lexeme("is")] [BinaryOperatorInfo(BinaryOpPrecedences.Casting)]
    Is,

    [Keyword("true")] TrueLiteral,

    [Keyword("false")] FalseLiteral,

    [Keyword("type")] Type,

    [Keyword("func")] Function,

    [Keyword("constructor")] Constructor,

    [Keyword("destructor")] Destructor,

    [Keyword("finalizer")] Finalizer,

    [Keyword("macro")] Macro,

    [Keyword("mixin")] Mixin,

    [Keyword("let")] Let,

    [Keyword("prop")] Property,

    [Keyword("event")] Event,

    [Keyword("raise")] Raise,

    [Keyword("mut")] Mutable,

    [Keyword("implements")] Implements,

    [Keyword("includes")] Includes,

    [Keyword("requires")] Requires,

    [Keyword("enum")] Enum,

    [Keyword("try")] Try,

    [Keyword("catch")] Catch,

    [Keyword("finally")] Finally,

    [Keyword("with")] With,
    [Keyword("rules")] Rules,

    [Keyword("match")] Match,

    [Keyword("struct")] Struct,

    [Keyword("class")] Class,

    [Keyword("interface")] Interface,

    [Keyword("bitfield")] Bitfield,

    [Keyword("nominal")] Nominal,

    [Keyword("default")] Default,

    [Keyword("sizeof")] SizeOf,
    [Keyword("stackalloc")] StackAlloc,

    [Keyword("fixed")] Fixed,

    [Keyword("typeof")] TypeOf,

    [Keyword("none")] None,

    [Keyword("delegate")] Delegate,

    [Keyword("get")] Get,

    [Keyword("set")] Set,

    [Keyword("init")] Init,

    [Keyword("switch")] Switch,

    [Keyword("case")] Case,

    [Keyword("break")] Break,

    [Keyword("continue")] Continue,

    [Keyword("return")] Return,

    [Keyword("yield")] Yield,

    [Keyword("when")] When,

    [Keyword("where")] Where,

    [Keyword("select")] Select,

    [Keyword("into")] Into,

    [Keyword("orderby")] OrderBy,

    [Keyword("if")] If,

    [Keyword("else")] Else,

    [Keyword("while")] While,

    [Keyword("do")] Do,

    [Keyword("in")] In,
    [Keyword("out")] Out,

    [Keyword("for")] For,

    [Keyword("const")] Const,

    [Keyword("global")] Global,

    [Keyword("static")] Static,

    [Keyword("async")] Async,

    [Keyword("await")] Await,

    [Keyword("abstract")] Abstract,

    [Keyword("sealed")] Sealed,

    [Keyword("extern")] Extern,

    [Keyword("virtual")] Virtual,

    [Keyword("override")] Override,

    [Keyword("super")] Super,

    [Keyword("self")] Self,

    [Keyword("of")] Of,

    [Keyword("implement")] Implement,

    [Keyword("operator")] Operator,

    [Keyword("public")] Public,

    [Keyword("internal")] Internal,

    [Keyword("protected")] Protected,

    [Keyword("private")] Private,

    [Keyword("import")] Import,

    [Keyword("module")] Module,

    [Keyword("using")] Using,

    [Keyword("union")] Union,

    [Keyword("throw")] Throw,

    [Keyword("unit")] Unit,
    [Keyword("unit_group")] UnitGroup,
    [Keyword("to")] To,
    [Keyword("from")] From,
    DocComment
}
