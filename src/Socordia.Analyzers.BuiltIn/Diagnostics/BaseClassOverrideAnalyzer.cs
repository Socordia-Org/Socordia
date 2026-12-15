using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC021: a class inherits an abstract member of its base class without overriding it.
// SOC022: a class inherits an overridable member of its base class and has no override of its own yet.
public sealed class BaseClassOverrideAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor AbstractDescriptor =
        new("SOC021", "Abstract member is not implemented", MessageSeverity.Error);

    public static readonly DiagnosticDescriptor VirtualDescriptor =
        new("SOC022", "Base member can be overridden", MessageSeverity.Info, "Style", ConfiguredSeverity.Suggestion);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        [AbstractDescriptor, VirtualDescriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var type in context.Unit.Declarations.Children.OfType<ClassDeclaration>())
        {
            if (type is InterfaceDeclaration or StructDeclaration || type.HasModifier(Modifier.Abstract))
                continue;

            var implemented = ImplementMembersSupport.CollectMethods(type, context.Units).ToList();

            foreach (var baseName in type.Implementations)
            {
                var contract = ImplementMembersSupport.Resolve(context, baseName);
                if (contract is not { Kind: ContractKind.Class })
                    continue;

                var missingAbstract = contract.Members
                    .Where(member => !member.IsStatic && member.IsAbstract
                                     && !ImplementMembersSupport.IsImplemented(member, implemented))
                    .ToList();
                var missingVirtual = contract.Members
                    .Where(member => !member.IsStatic && !member.IsAbstract
                                     && !ImplementMembersSupport.IsImplemented(member, implemented))
                    .ToList();

                if (missingAbstract.Count > 0)
                    Report(context, type, baseName, AbstractDescriptor, missingAbstract, "abstract member");

                if (missingVirtual.Count > 0)
                    Report(context, type, baseName, VirtualDescriptor, missingVirtual, "base member");
            }
        }
    }

    private static void Report(AnalysisContext context, ClassDeclaration type, Socordia.CodeAnalysis.AST.TypeNames.TypeName baseName,
        DiagnosticDescriptor descriptor, List<ContractMember> missing, string kind)
    {
        var span = ImplementMembersSupport.NameSpan(context.Unit, type) ?? type.Span;
        if (span is null)
            return;

        var names = string.Join(", ", missing.Select(member => $"'{member.Name}'"));
        var payload = new ImplementMembersPayload(type.Name, baseName.ToString() ?? string.Empty, false,
            missing.Select(member => ImplementMembersSupport.ToPlanMember(member, true)).ToList());

        context.Report(descriptor,
            $"Type '{type.Name}' does not override {kind}(s) of base class '{baseName}' ({names}).",
            span.Value, data: type.Name, node: type, payload: payload);
    }
}
