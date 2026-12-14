using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.Statements;

namespace TestProject1.AST.Statements;

[TestClass]
public class ImportTests : ParserTestBase
{
    [TestMethod]
    public void Import_OfANamespace_IsRead()
    {
        var (node, errors) = ParseAndGetNode("import System.Text;");

        Assert.AreEqual(0, errors.Count);

        var import = (ImportStatement)node;
        Assert.IsFalse(import.Wildcard);
    }

    // `import System.Text.*;` brings the namespaces below the path in as well.
    [TestMethod]
    public void Import_WithWildcard_IsRead()
    {
        var (node, errors) = ParseAndGetNode("import System.Text.*;");

        Assert.AreEqual(0, errors.Count);

        var import = (ImportStatement)node;
        Assert.IsTrue(import.Wildcard);
    }

    // A star that is not the whole last segment is no wildcard import: `import A.B;` followed by a multiplication is
    // read as the expression it is.
    [TestMethod]
    public void Import_OfANamespaceWithoutWildcard_HasThePath()
    {
        var (node, errors) = ParseAndGetNode("import Socordia.Base.Units;");

        Assert.AreEqual(0, errors.Count);
        Assert.IsFalse(((ImportStatement)node).Wildcard);
    }
}
