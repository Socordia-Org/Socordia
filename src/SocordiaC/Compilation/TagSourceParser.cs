using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.CodeAnalysis.Parsing.ParsePoints;

namespace SocordiaC.Compilation;

// Parses the source snippets stored with a tag declaration in metadata: the base type and the condition.
public static class TagSourceParser
{
    public static TypeName? ParseTypeName(string source, List<Message> messages) =>
        Parse(source, messages, parser => TypeNameParser.Parse(parser));

    public static AstNode? ParseExpression(string source, List<Message> messages) =>
        Parse(source, messages, parser => Expression.Parse(parser));

    private static T? Parse<T>(string source, List<Message> messages, Func<Parser, T?> parse) where T : class
    {
        var document = new TextFile("tag", source);
        var lexer = new Lexer();
        var tokens = lexer.Tokenize(document);
        var local = new List<Message>();
        var parser = new Parser(document, tokens, local);
        var result = parse(parser);
        messages.AddRange(lexer.Messages);
        messages.AddRange(local);
        return result;
    }
}
