using System.Xml;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using SocordiaC.Documentation;

namespace SocordiaC.Stages;

// Writes the doc comments of the types and functions to an XML file next to the assembly, once the assembly is saved.
public sealed class DocumentationStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        if (context.Settings.Documentation && !context.HasErrors)
        {
            Write(context);
        }

        return await next.Invoke(context);
    }

    private static void Write(Driver context)
    {
        var document = new XmlDocument();
        var members = document.CreateElement("members");
        document.AppendChild(document.CreateElement("doc")).AppendChild(members);

        var assembly = document.CreateElement("assembly");
        assembly.AppendChild(document.CreateElement("name")).InnerText = Path.GetFileNameWithoutExtension(context.Settings.OutputPath);
        document.DocumentElement!.InsertBefore(assembly, members);

        var ns = context.Settings.RootNamespace ?? string.Empty;
        foreach (var tree in context.Trees)
        {
            foreach (var declaration in tree.Declarations.Children.OfType<Declaration>())
            {
                AddMember(document, members, declaration, ns, null);

                // A class's own functions are documented under the class: M:Ns.Class.Method(...).
                if (declaration is ClassDeclaration cls)
                {
                    foreach (var member in cls.Children.OfType<Declaration>())
                    {
                        AddMember(document, members, member, ns, cls.Name);
                    }
                }
            }
        }

        var path = Path.ChangeExtension(context.Settings.OutputPath, ".xml");
        document.Save(path);
    }

    // A member is written only when its doc comment has text, under the summary the comment holds.
    private static void AddMember(XmlDocument document, XmlElement members, Declaration declaration, string ns, string? owner)
    {
        var id = MemberId.Of(declaration, ns, owner);
        var summary = declaration.DocCommentOrDefault?.Document.DocumentElement?.SelectSingleNode("summary")?.InnerText.Trim();
        if (id is null || string.IsNullOrEmpty(summary))
        {
            return;
        }

        var member = document.CreateElement("member");
        member.SetAttribute("name", id);
        member.AppendChild(document.CreateElement("summary")).InnerText = summary;

        // Each `param` of the comment is written under its name, as the C# compiler does.
        var root = declaration.DocCommentOrDefault!.Document.DocumentElement!;
        foreach (XmlElement param in root.SelectNodes("param")!.OfType<XmlElement>())
        {
            var paramElement = document.CreateElement("param");
            paramElement.SetAttribute("name", param.GetAttribute("name"));
            paramElement.InnerText = param.InnerText.Trim();
            member.AppendChild(paramElement);
        }

        members.AppendChild(member);
    }
}
