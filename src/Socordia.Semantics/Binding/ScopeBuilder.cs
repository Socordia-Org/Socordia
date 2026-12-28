using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.LSP.Core;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Binding;

// Finds the declaration a bare name refers to, and the names visible at a position.
internal static class ScopeBuilder
{
    // Local scopes win over outer ones, so a parameter or let binding shadows a top-level declaration with the same
    // name. Only bindings declared before the cursor are visible, which matches how the language reads top to bottom.
    public static AstNode? Resolve(RootBlock root, AstNode? cursorNode, string name)
    {
        // A pattern binding resolves to itself at its declaration.
        if (cursorNode is Identifier self && self.Name == name && PatternScopes.DeclaringPatternOf(self) is not null)
            return self;

        // The root block has no parent, and asking for it throws, so the walk stops at the last node with one.
        for (var node = cursorNode; node is not null; node = node.HasParent ? node.Parent : null)
        {
            var found = node switch
            {
                FunctionDefinition function => FromSignature(function.Signature, name),
                ClassDeclaration type => FromType(type, name),
                ForStatement loop => loop.VarExpr is Identifier variable && variable.Name == name ? variable : null,
                CatchStatement catchStatement =>
                    catchStatement.ExceptionValueName.Name == name ? catchStatement.ExceptionValueName : null,
                MatchArm arm when !PatternScopes.IsWithin(arm.Pattern, cursorNode) =>
                    PatternScopes.BindingNamed(PatternScopes.Bindings(arm.Pattern), name),
                IfStatement ifStatement when PatternScopes.IsWithin(ifStatement.Body, cursorNode) =>
                    FirstPatternBinding(PatternScopes.PositivePatterns(ifStatement.Condition), name),
                BinaryOperatorExpression { Operator: "&&" or "and" } binary
                    when PatternScopes.IsWithin(binary.Right, cursorNode) && PatternScopes.IsInIfCondition(binary) =>
                    FirstPatternBinding(PatternScopes.PositivePatterns(binary.Left), name),
                Block block => FromBlock(block, cursorNode, name),
                _ => null
            };

            if (found is not null)
                return found;
        }

        // Top-level declarations are visible throughout the file, regardless of where they are written.
        return root.Children.OfType<Declaration>().FirstOrDefault(declaration => DeclarationNames.Of(declaration) == name);
    }

    // Returns the deepest node whose span contains the offset.
    public static AstNode? Innermost(AstNode node, int offset)
    {
        foreach (var child in node.Children)
        {
            var inner = Innermost(child, offset);
            if (inner is not null)
                return inner;
        }

        return node.Span is { } span && offset >= span.Start && offset <= span.End ? node : null;
    }

    private static AstNode? FromSignature(Signature signature, string name) =>
        signature.Parameters.FirstOrDefault(parameter => parameter.Name == name);

    private static Identifier? FirstPatternBinding(IEnumerable<Pattern> patterns, string name) =>
        patterns.Select(pattern => PatternScopes.BindingNamed(PatternScopes.Bindings(pattern), name))
            .FirstOrDefault(binding => binding is not null);

    // Fields and methods of the type that contains the cursor are visible by their bare name inside its members.
    private static AstNode? FromType(ClassDeclaration type, string name) =>
        type.Children.OfType<Declaration>().FirstOrDefault(declaration => DeclarationNames.Of(declaration) == name);

    // Only bindings declared before the cursor are visible, which matches how the language reads top to bottom.
    private static AstNode? FromBlock(Block block, AstNode? cursorNode, string name)
    {
        var cursorStart = cursorNode?.Span?.Start ?? int.MaxValue;

        return block.Children.OfType<Declaration>()
            .Where(declaration => declaration.Span is { } span && span.Start <= cursorStart)
            .Where(declaration => DeclarationNames.Of(declaration) == name)
            .LastOrDefault();
    }

    // Every name visible at the offset: bindings of the enclosing scopes that are already declared, the fields of the
    // enclosing type and the declarations of the document. Documents the unit imports are added by the caller through
    // the optional lookup, because the import rules live with the language server.
    public static IReadOnlyList<Symbol> SymbolsInScope(CompilationUnit unit, int offset, CompletionFilter filter,
        Func<CompilationUnit, IEnumerable<Symbol>>? imported = null)
    {
        var symbols = new List<Symbol>();
        var cursorNode = Innermost(unit.Declarations, offset);

        for (var node = cursorNode; node is not null; node = node.HasParent ? node.Parent : null)
        {
            switch (node)
            {
                case Block block:
                    symbols.AddRange(block.Children.OfType<VariableStatement>()
                        .Where(statement => statement.Span is { } span && span.Start <= offset)
                        .Select(statement => SymbolFactory.FromDeclaration(statement, unit)));
                    break;
                case ForStatement { VarExpr: Identifier variable } loop:
                    symbols.Add(new Symbol(variable.Name, SymbolKind.Local, variable, unit,
                        new TypeSymbol(AstShapes.TypeDisplay(loop.Type as TypeName) ?? "none")));
                    break;
                case CatchStatement catchStatement:
                    symbols.Add(new Symbol(catchStatement.ExceptionValueName.Name, SymbolKind.Local,
                        catchStatement.ExceptionValueName, unit,
                        new TypeSymbol(catchStatement.ExceptionType.Name)));
                    break;
                case MatchArm arm when !PatternScopes.IsWithin(arm.Pattern, cursorNode):
                    AddPatternBindings(symbols, PatternScopes.Bindings(arm.Pattern), unit);
                    break;
                case IfStatement ifStatement when PatternScopes.IsWithin(ifStatement.Body, cursorNode):
                    foreach (var pattern in PatternScopes.PositivePatterns(ifStatement.Condition))
                        AddPatternBindings(symbols, PatternScopes.Bindings(pattern), unit);
                    break;
                case BinaryOperatorExpression { Operator: "&&" or "and" } binary
                    when PatternScopes.IsWithin(binary.Right, cursorNode) && PatternScopes.IsInIfCondition(binary):
                    foreach (var pattern in PatternScopes.PositivePatterns(binary.Left))
                        AddPatternBindings(symbols, PatternScopes.Bindings(pattern), unit);
                    break;
                case FunctionDefinition function:
                    symbols.AddRange(function.Signature.Parameters
                        .Select(parameter => SymbolFactory.FromDeclaration(parameter, unit)));
                    break;
                case ClassDeclaration type:
                    symbols.AddRange(type.Children.OfType<VariableStatement>()
                        .Select(field => SymbolFactory.FromDeclaration(field, unit)));
                    break;
            }
        }

        symbols.AddRange(unit.Declarations.Children.OfType<Declaration>()
            .Select(declaration => SymbolFactory.FromDeclaration(declaration, unit)));

        if (imported is not null)
            symbols.AddRange(imported(unit));

        // An attribute argument is a constant, so only enum members and immutable global values are offered there.
        var inAttribute = IsInAttribute(unit, offset);

        return symbols
            .Where(symbol => Matches(symbol, filter))
            .Where(symbol => !inAttribute || IsAttributeConstant(symbol))
            .GroupBy(symbol => symbol.Name)
            .Select(group => group.First())
            .ToList();
    }

    // An enum member, or an immutable value declared at the top of a document: the constants an attribute argument reads.
    private static bool IsAttributeConstant(Symbol symbol) => symbol.Kind switch
    {
        SymbolKind.EnumMember => true,
        SymbolKind.Local => symbol.Declaration is VariableStatement { IsMutable: false, Parent: RootBlock },
        _ => false
    };

    // Whether the offset lies inside an attribute, such as `@Permission(...)`. Only the attribute's own span counts, so the
    // declaration it decorates does not make its body an attribute argument.
    public static bool IsInAttribute(CompilationUnit unit, int offset) =>
        unit.Declarations.Children.OfType<Declaration>()
            .SelectMany(declaration => declaration.Attributes)
            .Any(attribute => attribute.Span is { } span && offset >= span.Start && offset <= span.End);

    private static void AddPatternBindings(List<Symbol> symbols, IEnumerable<Identifier> bindings, CompilationUnit unit)
    {
        foreach (var binding in bindings)
        {
            var type = PatternScopes.ExplicitBindingType(binding) is { } explicitType
                ? new TypeSymbol(AstShapes.TypeDisplay(explicitType) ?? explicitType.ToString())
                : null;
            symbols.Add(new Symbol(binding.Name, SymbolKind.Local, binding, unit, type));
        }
    }

    private static bool Matches(Symbol symbol, CompletionFilter filter) => filter switch
    {
        CompletionFilter.Types => symbol.Kind is SymbolKind.Type or SymbolKind.Unit or SymbolKind.UnitGroup
            or SymbolKind.TypeAlias or SymbolKind.Delegate or SymbolKind.Mixin,
        CompletionFilter.Values => symbol.Kind is SymbolKind.Local or SymbolKind.Parameter or SymbolKind.Field
            or SymbolKind.Property or SymbolKind.EnumMember or SymbolKind.Event,
        CompletionFilter.Functions => symbol.Kind is SymbolKind.Function or SymbolKind.Method
            or SymbolKind.Constructor or SymbolKind.Alias,
        _ => true
    };
}
