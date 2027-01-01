using System.Runtime.CompilerServices;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Parsing;

public sealed partial class Parser
{
    internal int Depth { get; set; }

    internal int MaxDepth => _options.MaxDepth;

    // Every recursive rule enters a level here, so deep input gives a diagnostic instead of a stack overflow.
    internal NestingScope Nest()
    {
        if (Depth >= _options.MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw new NestingTooDeepException(_options.MaxDepth);
        }

        Depth++;
        return new NestingScope(this);
    }

    internal int ErrorCount => Messages.Count + Iterator.Messages.Count;

    // Skips what is left of a construct that gave errors. One that still ended with `;` or `}` is complete, and
    // skipping would take the following one with it.
    internal void RecoverAfterError()
    {
        if (Iterator.Position > 0 && Iterator.Prev.Type is TokenType.Semicolon or TokenType.CloseCurly)
        {
            return;
        }

        SkipToRecoveryPoint();
    }

    // A failed `Match` leaves an empty name behind, and a declaration without a name is not kept.
    internal static bool IsUnnamed(AstNode node) => node switch
    {
        ModuleDeclaration module => module.Children.FirstOrDefault() is EmptyNode,
        FunctionDefinition function => string.IsNullOrEmpty(function.Signature.Name.Name),
        MixinDeclaration mixin => string.IsNullOrEmpty(mixin.Name),
        MacroDeclaration macro => string.IsNullOrEmpty(macro.Signature.Name.Name),
        ClassDeclaration type => string.IsNullOrEmpty(type.Name),
        EnumDeclaration @enum => string.IsNullOrEmpty(@enum.Name),
        UnionDeclaration union => string.IsNullOrEmpty(union.Name),
        VariableStatement variable => string.IsNullOrEmpty(variable.Name),
        PropertyDeclaration property => string.IsNullOrEmpty(property.Name),
        EventDeclaration @event => string.IsNullOrEmpty(@event.Name),
        _ => false
    };

    // Walks without recursion, because the tree may be the thing that is too deep for the stack.
    private bool IsTooDeep(AstNode root)
    {
        var pending = new Stack<(AstNode Node, int Depth)>();
        pending.Push((root, 1));

        while (pending.TryPop(out var current))
        {
            if (current.Depth > _options.MaxTreeDepth)
            {
                return true;
            }

            foreach (var child in current.Node.Children)
            {
                if (child is not null)
                {
                    pending.Push((child, current.Depth + 1));
                }
            }
        }

        return false;
    }

    // Skips a whole declaration by its braces, after its parse was given up in the middle.
    private void SkipDeclaration()
    {
        var depth = 0;

        while (!Iterator.AtEnd)
        {
            var type = Iterator.NextToken().Type;

            if (type == TokenType.OpenCurly)
            {
                depth++;
            }
            else if (type == TokenType.CloseCurly && --depth <= 0)
            {
                return;
            }
            else if (type == TokenType.Semicolon && depth == 0)
            {
                return;
            }
        }
    }
}
