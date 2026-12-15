using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;

namespace TestProject1;

[TestClass]
public class SpanCrlfTests
{
    [TestMethod]
    public void Spans_WithCrlfLineEndings_StillSpellTheirNames()
    {
        const string lf = "func First() { }\nfunc Second() { let value = 1; }\n";
        var crlf = lf.Replace("\n", "\r\n");

        var unit = CompilationUnit.FromText("crlf.scs", crlf);
        var text = unit.Document.Text.ToString();

        var second = unit.Declarations.Children.OfType<FunctionDefinition>().Single(f => f.Signature.Name.Name == "Second");
        var span = second.Signature.Name.Span!.Value;

        Assert.AreEqual("Second", text[span.Start..span.End]);
    }
}
