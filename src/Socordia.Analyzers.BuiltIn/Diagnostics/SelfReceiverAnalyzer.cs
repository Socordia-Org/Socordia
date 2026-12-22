using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC038: `self` is used outside a member, and `super` outside a member or in a class without a base class.
public sealed class SelfReceiverAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC038", "Receiver used outside a member", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var receiver in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations))
        {
            if (receiver is not (SelfExpression or SuperExpression) || receiver.Span is not { } span)
                continue;

            var name = receiver is SuperExpression ? "super" : "self";
            var owner = OwnerOf(receiver);

            if (owner is null)
            {
                context.Report(Descriptor, $"'{name}' is only valid inside a member.", span, data: name, node: receiver);
                continue;
            }

            // The parser keeps everything after `:` in Implementations, and BaseType stays empty, so a class with any
            // entry there may have a base class. Only a class with no entry at all is reported for `super`.
            if (receiver is SuperExpression && owner is ClassDeclaration { Implementations.Count: 0 })
            {
                context.Report(Descriptor, "'super' needs a base class, and this class has none.", span,
                    data: name, node: receiver);
            }
        }
    }

    // The class or implement block a receiver sits in, through its member function, or null outside any member.
    private static AstNode? OwnerOf(AstNode node)
    {
        for (var current = node.HasParent ? node.Parent : null; current is not null;
             current = current.HasParent ? current.Parent : null)
        {
            if (current is FunctionDefinition function && function.Parent is ClassDeclaration cls)
                return cls;

            if (current is FunctionDefinition { Parent: ImplementationDeclaration implement })
                return implement;

            // A getter or setter of a property is a member too, so `self` inside it is valid.
            if (current is FunctionDefinition { Parent: PropertyDeclaration { Parent: ClassDeclaration owner } })
                return owner;

            if (current is FunctionDefinition { Parent: PropertyDeclaration { Parent: ImplementationDeclaration block } })
                return block;
        }

        return null;
    }
}
