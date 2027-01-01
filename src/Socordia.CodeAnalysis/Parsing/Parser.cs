using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Parsing;

public sealed partial class Parser
{
    public readonly List<Message> Messages;

    private readonly ParseOptions _options;

    public Parser(TextFile document, List<Token> tokens, List<Message> messages)
    {
        _options = ParseOptions.Current;
        Document = document;
        Iterator = new TokenIterator(tokens, document, _options);
        Messages = messages;

        InitParsePoints();
    }

    public TextFile Document { get; }

    public TokenIterator Iterator { get; set; }

    public static CompilationUnit Parse(TextFile src) => Parse(src, ParseOptions.Current);

    // Never throws. An aborted parse returns the declarations read so far and a diagnostic.
    public static CompilationUnit Parse(TextFile src, ParseOptions options)
    {
        if (src.Text == null)
        {
            return new CompilationUnit
            {
                Declarations = new RootBlock([]),
                Messages = [Message.Error("The source file is empty")],
                Document = src
            };
        }

        using var scope = ParseOptions.Use(options);

        try
        {
            var lexer = new Lexer();
            var tokens = lexer.Tokenize(src);

            return new Parser(src, tokens, lexer.Messages).Program();
        }
        catch (Exception e)
        {
            return new CompilationUnit { Messages = [Message.Error(Describe(e))], Document = src };
        }
    }

    public CompilationUnit Program()
    {
        var body = new List<Declaration>();

        try
        {
            InvokeDeclarationParsePoints(declarations: body);
            Iterator.Match(TokenType.EOF);
        }
        catch (Exception e)
        {
            Messages.Add(Message.Error(Describe(e),
                Document.SafePosition(Iterator.Current.Start, Iterator.Current.Text.Length,
                    Iterator.Current.Line, Iterator.Current.Column)));
        }

        return new CompilationUnit
        {
            Messages = Messages.Concat(Iterator.Messages).ToList(),
            Declarations = new RootBlock(body),
            Document = Document
        };
    }

    private static string Describe(Exception e) => e switch
    {
        ParseAbortedException or NestingTooDeepException => e.Message,
        OperationCanceledException => "Parsing was stopped because it took too long",
        _ => $"The parser failed: {e.Message}"
    };
}