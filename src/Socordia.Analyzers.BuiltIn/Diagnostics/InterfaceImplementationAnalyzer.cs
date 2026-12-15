using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC020: a class or struct names an interface in its base list but has no method for one of the interface's members.
public sealed class InterfaceImplementationAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC020", "Interface is not implemented", MessageSeverity.Error);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var type in context.Unit.Declarations.Children.OfType<ClassDeclaration>())
        {
            if (type is InterfaceDeclaration || type.HasModifier(Modifier.Abstract))
                continue;

            var implemented = ImplementMembersSupport.CollectMethods(type, context.Units).ToList();

            foreach (var implementation in type.Implementations)
            {
                var contract = ImplementMembersSupport.Resolve(context, implementation);
                if (contract is not { Kind: ContractKind.Interface })
                    continue;

                var missing = contract.Members
                    .Where(member => !member.IsStatic && !ImplementMembersSupport.IsImplemented(member, implemented))
                    .ToList();
                if (missing.Count == 0)
                    continue;

                var span = ImplementMembersSupport.NameSpan(context.Unit, type) ?? type.Span;
                if (span is null)
                    continue;

                var names = string.Join(", ", missing.Select(member => $"'{member.Name}'"));
                var payload = new ImplementMembersPayload(type.Name, implementation.ToString() ?? string.Empty, true,
                    missing.Select(member => ImplementMembersSupport.ToPlanMember(member, false)).ToList());

                context.Report(Descriptor,
                    $"Type '{type.Name}' does not implement interface '{implementation}' (missing: {names}).",
                    span.Value, data: type.Name, node: type, payload: payload);
            }
        }
    }
}
