using System.Net;
using System.Text;
using System.Xml;

namespace SocordiaC.Documentation;

// Writes the collected documentation as an XML documentation file or as static HTML API pages.
public static class DocumentationWriter
{
    public static void WriteXml(Driver driver, string path, string? assemblyName = null)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var document = new XmlDocument();
        var members = document.CreateElement("members");
        document.AppendChild(document.CreateElement("doc")).AppendChild(members);

        var assembly = document.CreateElement("assembly");
        var name = assemblyName ?? (string.IsNullOrWhiteSpace(driver.Settings.RootNamespace)
            ? Path.GetFileNameWithoutExtension(fullPath)
            : driver.Settings.RootNamespace);
        assembly.AppendChild(document.CreateElement("name")).InnerText = name;
        document.DocumentElement!.InsertBefore(assembly, members);

        foreach (var item in DocumentationModel.Collect(driver))
        {
            var member = document.CreateElement("member");
            member.SetAttribute("name", item.Id);
            member.AppendChild(document.CreateElement("summary")).InnerText = item.Summary;

            foreach (var parameter in item.Parameters)
            {
                var paramElement = document.CreateElement("param");
                paramElement.SetAttribute("name", parameter.Name);
                paramElement.InnerText = parameter.Text;
                member.AppendChild(paramElement);
            }

            members.AppendChild(member);
        }

        document.Save(fullPath);
    }

    public static void WriteHtml(Driver driver, string directory)
    {
        var fullDirectory = Path.GetFullPath(directory);
        Directory.CreateDirectory(fullDirectory);

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pages = new List<(DocumentationMember Member, string FileName)>();

        foreach (var member in DocumentationModel.Collect(driver))
        {
            var baseName = SafeFileName(member.Id);
            var fileName = baseName + ".html";
            var suffix = 2;
            while (!usedNames.Add(fileName))
            {
                fileName = $"{baseName}-{suffix++}.html";
            }

            pages.Add((member, fileName));
        }

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        foreach (var (member, fileName) in pages)
        {
            File.WriteAllText(Path.Combine(fullDirectory, fileName), RenderPage(member), encoding);
        }

        File.WriteAllText(Path.Combine(fullDirectory, "index.html"), RenderIndex(pages), encoding);
    }

    private static string SafeFileName(string memberId)
    {
        var builder = new StringBuilder(memberId.Length);
        foreach (var character in memberId)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-');
        }

        return builder.Length == 0 ? "member" : builder.ToString();
    }

    private static string RenderIndex(IReadOnlyList<(DocumentationMember Member, string FileName)> pages)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"en\">");
        builder.AppendLine("<head><meta charset=\"utf-8\"><title>Socordia API</title></head>");
        builder.AppendLine("<body>");
        builder.AppendLine("<h1>Socordia API</h1>");

        if (pages.Count == 0)
        {
            builder.AppendLine("<p>No documented members.</p>");
        }
        else
        {
            builder.AppendLine("<ul>");
            foreach (var (member, fileName) in pages)
            {
                builder.Append("<li><a href=\"")
                    .Append(Encode(fileName))
                    .Append("\">")
                    .Append(Encode(member.Id))
                    .Append("</a> - ")
                    .Append(Encode(member.Summary))
                    .AppendLine("</li>");
            }

            builder.AppendLine("</ul>");
        }

        builder.AppendLine("</body>");
        builder.AppendLine("</html>");
        return builder.ToString();
    }

    private static string RenderPage(DocumentationMember member)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"en\">");
        builder.Append("<head><meta charset=\"utf-8\"><title>")
            .Append(Encode(member.Id))
            .AppendLine("</title></head>");
        builder.AppendLine("<body>");
        builder.AppendLine("<nav><a href=\"index.html\">Index</a></nav>");
        builder.Append("<h1>").Append(Encode(member.Id)).AppendLine("</h1>");
        builder.Append("<p>").Append(Encode(member.Summary)).AppendLine("</p>");

        if (member.Parameters.Count > 0)
        {
            builder.AppendLine("<h2>Parameters</h2>");
            builder.AppendLine("<ul>");
            foreach (var parameter in member.Parameters)
            {
                builder.Append("<li><code>")
                    .Append(Encode(parameter.Name))
                    .Append("</code>: ")
                    .Append(Encode(parameter.Text))
                    .AppendLine("</li>");
            }

            builder.AppendLine("</ul>");
        }

        builder.AppendLine("</body>");
        builder.AppendLine("</html>");
        return builder.ToString();
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
