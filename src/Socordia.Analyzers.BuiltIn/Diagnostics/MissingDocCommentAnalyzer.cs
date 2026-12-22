using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC007: a function or a type has no documentation comment.
public sealed class MissingDocCommentAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC007", "Missing doc comment", MessageSeverity.Warning, DefaultLevel: ConfiguredSeverity.None);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            // A member of a type or of an implement block only carries a documentation comment when the parser read
            // one, so the getter that throws for other declarations is not used here.
            if (function.Span is not { } span || function.DocCommentOrDefault is not null)
                continue;

            // A constructor, a destructor and a finalizer only set up or release the instance: what they do is the
            // type's documentation, not theirs.
            if (function is ConstructorDefinition or DestructorDefinition or FinalizerDefinition)
                continue;

            // An operator is named after the symbol it stands for, and the declaration says what it does by its
            // signature: `operator func add(lhs, rhs) -> Point` needs no sentence beside it.
            if (function.HasModifier(Modifier.Operator))
                continue;

            // A module initializer is called by the runtime and never by the code around it, so it is no part of the
            // module's interface.
            if (function.Annotations.Any(annotation => annotation.Is("ModuleInitializer")))
                continue;

            // The entry point is exempt: a main function does not need a doc comment.
            if (string.Equals(function.Signature.Name.Name, "main", StringComparison.Ordinal))
                continue;

            context.Report(Descriptor,
                $"Function '{function.Signature.Name.Name}' has no documentation comment.",
                function.Signature.Name.Span ?? span,
                data: function.Signature.Name.Name,
                node: function);
        }

        // A type is declared once and used everywhere, so its documentation matters as much as that of a function.
        foreach (var type in TypeDeclarations(context.Unit.Declarations))
        {
            if (type.Span is not { } span || type.DocCommentOrDefault is not null)
                continue;

            if (DeclarationNames.Of(type) is not { Length: > 0 } name)
                continue;

            context.Report(Descriptor,
                $"{KindOf(type)} '{name}' has no documentation comment.",
                NameSpan(type) ?? span,
                data: name,
                node: type);
        }
    }

    // The declarations that introduce a type, wherever they stand: a type can also be declared inside another one.
    private static IEnumerable<Declaration> TypeDeclarations(AstNode root) =>
        AstTraversal.DescendantsAndSelfDistinct(root).OfType<Declaration>().Where(IsType);

    // A unit is a name for a scale, not a type with behaviour of its own, and a base library declares dozens of them:
    // `unit m of f64;` needs no sentence beside it.
    private static bool IsType(Declaration declaration) => declaration
        is ClassDeclaration or EnumDeclaration or UnionDeclaration
        or DelegateDeclaration or TypeAliasDeclaration or BitFieldDeclaration or MixinDeclaration;

    // The name of a declaration, or null when it is not written as a single identifier.
    private static (int Start, int End)? NameSpan(Declaration declaration) =>
        AstTraversal.DescendantsAndSelfDistinct(declaration).OfType<Identifier>()
            .FirstOrDefault(identifier => string.Equals(identifier.Name, DeclarationNames.Of(declaration),
                StringComparison.Ordinal))?.Span;

    private static string KindOf(Declaration declaration) => declaration switch
    {
        StructDeclaration => "Struct",
        InterfaceDeclaration => "Interface",
        ClassDeclaration => "Class",
        EnumDeclaration => "Enum",
        UnionDeclaration => "Union",
        DelegateDeclaration => "Delegate",
        TypeAliasDeclaration => "Type alias",
        BitFieldDeclaration => "Bit field",
        MixinDeclaration => "Mixin",
        UnitGroupDeclaration => "Unit group",
        _ => "Type"
    };
}
