namespace Socordia.LSP.Analysis;

// The built-in analyzers. The editor and the compiler both run this list, so a rule reports the same in both.
public static class BuiltIn
{
    public static IReadOnlyList<IDiagnosticAnalyzer> All { get; } =
    [
        new MissingImportAnalyzer(),
        new DuplicateImportAnalyzer(),
        new UnusedImportAnalyzer(),
        new MissingReturnTypeAnalyzer(),
        new UnusedLocalAnalyzer(),
        new UnreachableCodeAnalyzer(),
        new MissingDocCommentAnalyzer(),
        new DocCommentMismatchAnalyzer(),
        new MixedOperatorsAnalyzer(),
        new UnusedParameterAnalyzer(),
        new EmptyBlockAnalyzer(),
        new ShadowedLocalAnalyzer(),
        new MagicNumberAnalyzer(),
        new TypeNameAnalyzer(),
        new UnusedFunctionAnalyzer(),
        new UnsortedImportsAnalyzer(),
        new ExtraBlankLinesAnalyzer(),
        new TrailingWhitespaceAnalyzer(),
        new NamingPrefixAnalyzer(),
        new InterfaceImplementationAnalyzer(),
        new BaseClassOverrideAnalyzer(),
        new ImplementBlockAnalyzer(),
        new AsyncWithoutAwaitAnalyzer(),
        new UnusedTypeAnalyzer(),
        new UnusedPropertyAnalyzer(),
        new ConstantConditionAnalyzer(),
        new LoopClosureCaptureAnalyzer(),
        new AwaitOutsideAsyncAnalyzer(),
        new DuplicateMemberAnalyzer(),
        new UnknownOperatorNameAnalyzer(),
        new ImmutableAssignmentAnalyzer(),
        new SelfReceiverAnalyzer(),
        new PrivateMemberAccessAnalyzer(),
        new UnknownMemberAnalyzer(),
        new ArgumentCountAnalyzer(),
        new MixinOperatorOnFieldAnalyzer(),
        new UnusedMixinRuleAnalyzer(),
        new PreferCancellationTokenOverloadAnalyzer(),
        new ExhaustivenessAnalyzer(),
        new RawFloatEqualityAnalyzer(),
    ];
}
