using System.Reflection;
using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Mixins;

// Writes the template of a mixin declaration into the type it compiles to. The declaration leaves the tree and its
// members are expanded into every type that includes it, so the template is what remains of it in the assembly: a
// compilation that references the library reads it instead of the source.
public static class MixinTemplateWriter
{
    // The method of the mixin's type that returns the template.
    public const string DescribeName = "Describe";

    public static void Emit(Driver context, TypeDef type, MixinDeclaration mixin, string documentText)
    {
        var resolver = context.Compilation.Module.Resolver;
        var builderType = resolver.Import(typeof(MixinTemplateBuilder));
        var templateType = resolver.Import(typeof(MixinTemplate));

        var describe = type.CreateMethod(DescribeName, new TypeSig(templateType), [],
            MethodAttributes.Public | MethodAttributes.Static);
        describe.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<TemplateAttribute>());
        describe.Body = new MethodBody(describe);

        var ir = new IRBuilder(describe.Body.CreateBlock());
        var template = describe.Body.CreateVar(builderType, "template");

        ir.CreateStore(template, ir.CreateNewObj(builderType.FindMethod(".ctor"), []));

        void Call(string name, params Value[] arguments) =>
            ir.CreateCallVirt(builderType.FindMethod(name), [ir.CreateLoad(template), .. arguments]);

        void Text(string name, string value) => Call(name, ConstString.Create(value));

        Text("Name", mixin.Name);
        Call("Kinds", ConstInt.CreateI((int)KindsOf(mixin)));

        foreach (var parameter in mixin.Parameters)
        {
            Call("Parameter", ConstString.Create(parameter.Name), ConstString.Create(parameter.Type.ToString()),
                ConstString.Create(DefaultText(parameter, documentText)));
        }

        foreach (var requirement in mixin.Requirements)
            Text("Requires", requirement.ToString());

        foreach (var implementation in mixin.Implementations)
            Text("Implements", implementation.ToString());

        foreach (var annotation in mixin.Annotations)
            Text("Annotation", AnnotationText(annotation));

        foreach (var member in mixin.Members)
        {
            if (member is EmptyNode)
                continue;

            Call("Member", ConstInt.CreateI((int)KindOf(member)));
            Text("Literal", MemberText(member, documentText));
        }

        // The rules are the code a `$code` placeholder needs; a rule block itself never becomes a member.
        foreach (var rule in MixinSourceText.RulesOf(DeclarationText(mixin, documentText)))
            Call("Rule", ConstString.Create(rule.Side), ConstString.Create(string.Join(", ", rule.Types)),
                ConstString.Create(rule.Code));

        ir.CreateReturn(ir.CreateCallVirt(builderType.FindMethod("Build"), [ir.CreateLoad(template)]));

        describe.ILBody = ILGenerator.GenerateCode(describe.Body);
    }

    // `for` names the kinds as keywords; without it a mixin fits every kind.
    public static MixinKinds KindsOf(MixinDeclaration mixin)
    {
        if (mixin.TargetKinds.Count == 0)
            return MixinKinds.Any;

        var kinds = MixinKinds.None;
        foreach (var kind in mixin.TargetKinds)
            kinds |= MixinKindNames.Parse(kind);

        return kinds == MixinKinds.None ? MixinKinds.Any : kinds;
    }

    private static MixinMemberKind KindOf(AstNode member) => member switch
    {
        VariableStatement => MixinMemberKind.Field,
        PropertyDeclaration => MixinMemberKind.Property,
        FunctionDefinition => MixinMemberKind.Function,
        IndexerDeclaration => MixinMemberKind.Indexer,
        ImplementationDeclaration => MixinMemberKind.Implementation,
        _ => MixinMemberKind.Other
    };

    // A member as it was written, without the `$rule` blocks it may hold: they are the template's rules, and the
    // writer reads them from the declaration independently of the member they stand in.
    private static string MemberText(AstNode member, string documentText) =>
        MixinSourceText.WithoutRules(SourceOf(member, documentText));

    private static string DeclarationText(MixinDeclaration mixin, string documentText) => SourceOf(mixin, documentText);

    private static string SourceOf(AstNode node, string documentText) =>
        node.Span is { } span && span.Start >= 0 && span.End <= documentText.Length
            ? documentText[span.Start..span.End]
            : string.Empty;

    // A default is written in the mixin's own document, so its text stands where the parameter is declared.
    private static string DefaultText(ParameterDeclaration parameter, string documentText) =>
        parameter.DefaultValue is { } value ? SourceOf(value, documentText) : string.Empty;

    private static string AnnotationText(Annotation annotation)
    {
        var arguments = annotation.Children
            .OfType<Socordia.CodeAnalysis.AST.Literals.LiteralNode>()
            .Select(literal => literal.Value is string text ? "\"" + text + "\"" : literal.Value?.ToString())
            .ToList();

        return "@" + annotation.Name + (arguments.Count > 0 ? "(" + string.Join(", ", arguments) + ")" : string.Empty);
    }
}