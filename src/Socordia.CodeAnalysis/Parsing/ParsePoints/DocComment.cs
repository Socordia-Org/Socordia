using Socordia.CodeAnalysis.AST;
using System.Xml;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

public sealed class DocCommentParser
{
    public static DocComment Parse(Parser parser)
    {
        var comment = parser.Iterator.Match(TokenType.DocComment);
        var xmlDocument = new XmlDocument();
        try
        {
            xmlDocument.LoadXml($"<root>{comment.Text}</root>");
        }
        catch (XmlException)
        {
            // While a comment is being typed it can be incomplete XML; the editor still needs the document to parse.
            xmlDocument.LoadXml("<root />");
        }

        return new DocComment(xmlDocument);
    }

    public static bool TryParse(Parser parser, out DocComment? node)
    {
        var result = parser.Iterator.IsMatch(TokenType.DocComment);

        node = result ? Parse(parser) : null;
        return result;
    }
}