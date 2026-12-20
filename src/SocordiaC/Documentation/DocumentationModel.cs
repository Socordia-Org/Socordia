using System.Xml;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace SocordiaC.Documentation;

public sealed record DocumentationParameter(string Name, string Text);

public sealed record DocumentationMember(string Id, string Summary, IReadOnlyList<DocumentationParameter> Parameters);

// Collects the documented declarations with the same rules as the XML documentation stage: top-level types and
// functions, plus the direct functions of each type.
public static class DocumentationModel
{
    public static IReadOnlyList<DocumentationMember> Collect(Driver driver)
    {
        var result = new List<DocumentationMember>();
        var ns = driver.Settings.RootNamespace ?? string.Empty;

        foreach (var tree in driver.Trees)
        {
            foreach (var declaration in tree.Declarations.Children.OfType<Declaration>())
            {
                Add(result, declaration, ns, null);

                if (declaration is ClassDeclaration cls)
                {
                    foreach (var member in cls.Children.OfType<Declaration>())
                    {
                        Add(result, member, ns, cls.Name);
                    }
                }
            }
        }

        return result;
    }

    private static void Add(List<DocumentationMember> result, Declaration declaration, string ns, string? owner)
    {
        var id = MemberId.Of(declaration, ns, owner);
        var root = declaration.DocCommentOrDefault?.Document.DocumentElement;
        var summary = root?.SelectSingleNode("summary")?.InnerText.Trim();
        if (id is null || string.IsNullOrEmpty(summary))
        {
            return;
        }

        var parameters = new List<DocumentationParameter>();
        foreach (XmlElement param in root!.SelectNodes("param")!.OfType<XmlElement>())
        {
            parameters.Add(new DocumentationParameter(param.GetAttribute("name"), param.InnerText.Trim()));
        }

        result.Add(new DocumentationMember(id, summary, parameters));
    }
}
