using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Binding;
using SocordiaC.Compilation.Scoping;
using System.Collections.Immutable;

namespace SocordiaC.Compilation;

// Adapts the compiler's per-compilation state to the shared type-name binder, so written type names resolve through the
// same rules the semantic model uses.
internal sealed class CompilerTypeNameContext : TypeNameBinderContext
{
    private readonly ModuleDef _module;
    private List<string>? _visibleNamespaces;

    private CompilerTypeNameContext(ModuleDef module, TypeDef? containingType, string? containingNamespace,
        AstNode lookupNode, AstNode? reportNode, IReadOnlyList<GenericParamType>? methodParams)
    {
        _module = module;
        ContainingType = containingType;
        ContainingNamespace = containingNamespace;
        LookupNode = lookupNode;
        ReportNode = reportNode;
        MethodParams = methodParams;
    }

    public static CompilerTypeNameContext Create(TypeDef containingType, AstNode lookupNode, AstNode? reportNode,
        IReadOnlyList<GenericParamType>? methodParams) =>
        new(containingType.Module, containingType, containingType.Namespace, lookupNode, reportNode, methodParams);

    public static CompilerTypeNameContext CreateAtNamespace(ModuleDef module, string containingNamespace,
        AstNode lookupNode, AstNode? reportNode, IReadOnlyList<GenericParamType>? methodParams) =>
        new(module, null, containingNamespace, lookupNode, reportNode, methodParams);

    public override ModuleDef Module => _module;

    public override TypeDef? ContainingType { get; }

    public override string? ContainingNamespace { get; }

    public override AstNode LookupNode { get; }

    public override AstNode? ReportNode { get; }

    public override IReadOnlyList<GenericParamType>? MethodParams { get; }

    public override string RootNamespace => Utils.RootNamespace;

    public override IEnumerable<string> VisibleNamespaces =>
        _visibleNamespaces ??= Utils.VisibleNamespaces(LookupNode).ToList();

    public override TypeName? ResolveTypeAlias(string name) =>
        (LookupNode.Root.Tag as Scope)?.TryGetTypeAlias(name, out var alias) == true ? alias : null;

    public override bool TryGetPrimitiveType(string name, out TypeDesc? type) =>
        TypeDeducer.TryGetPrimitiveType(name, Module.Resolver, out type);

    public override TypeDesc? CreateDisjunction(DisjunctionTypeName node, Func<TypeName, TypeDesc?> resolveMember) =>
        DisjunctionTypes.GetOrCreate(node, Module, resolveMember);

    public override void ValidateTags(TaggedTypeName node, TypeDesc baseType) =>
        Utils.ValidateTags(node, baseType, ContainingType);

    public override TypeDef? FindUnitGroup(string groupName) => Utils.FindUnitGroup(Module, LookupNode, groupName);

    public override void ScheduleGenericConstraintCheck(TypeDef definition, ImmutableArray<TypeDesc> arguments,
        AstNode reportNode) =>
        Utils.ScheduleGenericConstraintCheck(definition, arguments, reportNode);
}
