using System.Text;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace SocordiaC.Stages;

// An enum with `string` as its base type has no CLR counterpart, so it is rewritten into a class before the types are
// collected. Each member becomes a static instance that carries its text in `Value`, and `Equality` compares the texts.
public static class StringEnumRewriter
{

    public static void Rewrite(CompilationUnit unit, List<Message> messages)
    {
        foreach (var declaration in unit.Declarations.Children.OfType<EnumDeclaration>().ToList())
        {
            if (declaration.BaseType is not SimpleTypeName { Name: "string" })
            {
                continue;
            }

            Validate(declaration, messages);

            var source = ClassSource(declaration);
            var replacement = CompilationUnit.FromText(unit.Document.Name, source);

            var index = unit.Declarations.Children.IndexOf(declaration);
            unit.Declarations.Children.RemoveAt(index);

            foreach (var type in replacement.Declarations.Children.OfType<ClassDeclaration>().ToList())
            {
                type.IsStringEnum = true;
                replacement.Declarations.Children.Remove(type);
                unit.Declarations.Children.Insert(index++, type);
            }
        }
    }

    // A member needs a text, texts are unique, and a mixin on the enum is refused: the class is not the enum it was
    // written as, so the members a mixin adds would be lost.
    private static void Validate(EnumDeclaration declaration, List<Message> messages)
    {
        if (declaration.Includes.Count > 0)
        {
            messages.Add(Message.Error($"String enum '{declaration.Name}' cannot include mixins."));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var member in declaration.Children.OfType<EnumMemberDeclaration>())
        {
            if (member.Value is not LiteralNode { Value: string text })
            {
                messages.Add(Message.Error(
                    $"String enum member '{member.Name.Name}' needs a text value."));
                continue;
            }

            if (!seen.Add(text))
            {
                messages.Add(Message.Error(
                    $"String enum value '{text}' is used by more than one member."));
            }
        }
    }

    // The position of a case in the declaration, which is the index its instance is built with.
    private static int ReadIndex(EnumDeclaration declaration, EnumMemberDeclaration member) =>
        declaration.Children.OfType<EnumMemberDeclaration>().ToList().IndexOf(member);

    private static string ClassSource(EnumDeclaration declaration)
    {
        var name = declaration.Name;
        var builder = new StringBuilder();

        builder.Append($"public class {name}\n{{\n");
        builder.Append($"    let Value: string;\n");
        builder.Append($"    let Index: i32;\n\n");
        builder.Append($"    constructor(value: string, index: i32)\n    {{\n");
        builder.Append($"        self.Value = value;\n        self.Index = index;\n    }}\n\n");
        builder.Append($"    operator func equality(lhs: {name}, rhs: {name}) -> bool\n    {{\n");
        builder.Append("        return lhs.Index == rhs.Index;\n    }\n");

        // The index is the case's position in the declaration, so matching and equality compare numbers, not texts.
        var index = 0;
        foreach (var member in declaration.Children.OfType<EnumMemberDeclaration>())
        {
            var text = member.Value is LiteralNode { Value: string literal } ? literal : string.Empty;
            builder.Append($"\n    static let {member.Name.Name}: {name} = {name}::new(\"{text}\", {index++});\n");
        }

        // An integer converts to the case at that position, the same index a CLR enum's value would select. An integer
        // without a case throws, as Parse does for an unknown text.
        builder.Append($"\n    operator func implicit(value: i32) -> {name}\n    {{\n");
        foreach (var member in declaration.Children.OfType<EnumMemberDeclaration>())
        {
            builder.Append($"        if value == {ReadIndex(declaration, member)} {{ return {name}::{member.Name.Name}; }}\n");
        }

        builder.Append("        throw System.ArgumentException::new(\"Unknown value\");\n    }\n");

        // Parse turns a text into its member and throws when no member has that text, as EnumMembers.Parse does.
        builder.Append($"\n    static func Parse(text: string) -> {name}\n    {{\n");
        foreach (var member in declaration.Children.OfType<EnumMemberDeclaration>())
        {
            var text = member.Value is LiteralNode { Value: string literal } ? literal : string.Empty;
            builder.Append($"        if text == \"{text}\" {{ return {name}::{member.Name.Name}; }}\n");
        }

        builder.Append("        throw System.ArgumentException::new(\"Unknown value\");\n    }\n");

        builder.Append("}\n");

        return builder.ToString();
    }
}
