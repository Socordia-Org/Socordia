using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using System.Xml;

namespace SocordiaC.Stages;

// Writes the documentation comments of the declarations to an XML file next to the assembly, as C# does with
// --doc. The file is written only when the assembly was written, so it never describes a missing or broken build.
public sealed class DocumentationStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        if (!context.HasErrors && context.Settings.Documentation)
        {
            Write(context);
        }

        return await next.Invoke(context);
    }

    private static void Write(Driver context)
    {
        var members = new XmlDocument();
        var root = members.CreateElement("doc");
        members.AppendChild(root);

        var assembly = members.CreateElement("assembly");
        var name = members.CreateElement("name");
        name.InnerText = Path.GetFileNameWithoutExtension(context.Settings.OutputPath);
        assembly.AppendChild(name);
        root.AppendChild(assembly);

        var list = members.CreateElement("members");
        root.AppendChild(list);

        // The members of the module are qualified by its namespace, the root namespace of the output.
        var ns = context.Settings.RootNamespace ?? string.Empty;
        var namespacePrefix = ns.Length == 0 ? string.Empty : ns + ".";
        foreach (var trees in context.Trees.Select(unit => unit.Declarations))
        {
            foreach (var declaration in trees.Children.OfType<Declaration>())
            {
                AddDeclaration(members, list, declaration, namespacePrefix);
            }
        }

        var path = Path.ChangeExtension(context.Settings.OutputPath, ".xml");
        members.Save(path);
    }

    // Adds the declaration's documentation under its MSBuild member id, then its members. Declarations without a doc
    // comment are skipped, but their members are still visited, since a member can carry one of its own.
    private static void AddDeclaration(XmlDocument document, XmlElement list, Declaration declaration, string prefix)
    {
        var id = IdOf(declaration, prefix);
        if (id is not null && declaration.DocCommentOrDefault is { } comment)
        {
            var member = document.CreateElement("member");
            member.SetAttribute("name", id);
            member.InnerXml = comment.Document.DocumentElement?.InnerXml ?? string.Empty;
            list.AppendChild(member);
        }

        var nested = declaration is ClassDeclaration type ? type.Name + "." : prefix;
        foreach (var child in declaration.Children.OfType<Declaration>())
        {
            AddDeclaration(document, list, child, nested);
        }
    }

    // The member id of a declaration: T: for a type, M: for a function with its parameter types, P: for a property.
    // The ids use the .NET names the way MSBuild does, qualified by the namespace of the module.
    private static string? IdOf(Declaration declaration, string prefix) => declaration switch
    {
        ClassDeclaration type => $"T:{Qualified(prefix, type.Name)}",
        FunctionDefinition function => $"M:{Qualified(prefix, function.Signature.Name.Name)}"
                                       + ParameterTypes(function),
        PropertyDeclaration property => $"P:{Qualified(prefix, property.Name)}",
        _ => null
    };

    private static string Qualified(string prefix, string name) => prefix.Length == 0 ? name : prefix + name;

    private static string ParameterTypes(FunctionDefinition function)
    {
        var types = function.Signature.Parameters.Select(parameter => NetName(parameter.Type?.ToString() ?? string.Empty));
        var joined = string.Join(",", types);
        return joined.Length == 0 ? string.Empty : $"({joined})";
    }

    // The .NET name of a Socordia type name: `i32` is `System.Int32`. A name that is not a primitive is kept as written.
    private static string NetName(string socordia) => socordia switch
    {
        "bool" => "System.Boolean",
        "u8" => "System.Byte",
        "i8" => "System.SByte",
        "i16" => "System.Int16",
        "u16" => "System.UInt16",
        "i32" => "System.Int32",
        "u32" => "System.UInt32",
        "i64" => "System.Int64",
        "u64" => "System.UInt64",
        "f32" => "System.Single",
        "f64" => "System.Double",
        "char" => "System.Char",
        "string" => "System.String",
        "obj" => "System.Object",
        _ => socordia
    };
}
