using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.LSP.Core;

// The name a declaration introduces. Unlike Workspace.NameOf, this also covers the declarations that keep their
// name in a property, so completion can offer types and units by name.
public static class DeclarationNames
{
    public static string? Of(Declaration declaration) => declaration switch
    {
        FunctionDefinition function => function.Signature.Name.Name,
        MacroDeclaration macro => macro.Signature.Name.Name,
        MixinDeclaration mixin => mixin.Name,
        DelegateDeclaration @delegate => (@delegate.Children.FirstOrDefault() as Signature)?.Name.Name,
        TypeAliasDeclaration alias => alias.Name.Name,
        VariableStatement variable => variable.Name,
        PropertyDeclaration property => property.Name,
        EventDeclaration evt => evt.Name,
        ClassDeclaration type => type.Name,
        EnumDeclaration @enum => @enum.Name,
        EnumMemberDeclaration member => member.Name.Name,
        UnionDeclaration union => union.Name,
        BitFieldDeclaration bitField => bitField.Name,
        UnitDeclaration unit => unit.Name,
        UnitGroupDeclaration group => group.Name,
        ModuleDeclaration module => module.Canonicalize(),
        _ => declaration.Children.OfType<Identifier>().FirstOrDefault()?.Name
    };
}
