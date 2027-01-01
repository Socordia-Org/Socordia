using System.Reflection;
using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;
using MethodBody = Cilica.IR.MethodBody;
using TemplateArgument = Socordia.CodeAnalysis.Mixins.Templates.TemplateArgument;
using TemplateMemberLoop = Socordia.CodeAnalysis.Mixins.Templates.TemplateMemberLoop;
using TemplateMemberName = Socordia.CodeAnalysis.Mixins.Templates.TemplateMemberName;
using TemplateMemberType = Socordia.CodeAnalysis.Mixins.Templates.TemplateMemberType;
using TemplateTypeLoop = Socordia.CodeAnalysis.Mixins.Templates.TemplateTypeLoop;
using TemplateElementType = Socordia.CodeAnalysis.Mixins.Templates.TemplateElementType;
using TemplateRuleCode = Socordia.CodeAnalysis.Mixins.Templates.TemplateRuleCode;
using TemplateLiteral = Socordia.CodeAnalysis.Mixins.Templates.TemplateLiteral;
using TemplateSelf = Socordia.CodeAnalysis.Mixins.Templates.TemplateSelf;
using TemplateValue = Socordia.CodeAnalysis.Mixins.Templates.TemplateValue;

namespace SocordiaC.Compilation.Mixins;

// Writes the template of a mixin declaration into the type it compiles to. The declaration leaves the tree and its
// members are expanded into every type that includes it, so the template is what remains of it in the assembly.
//
// The code of a member is written fragment by fragment, so the expansion reads what the code means instead of searching
// a text for its placeholders.
public static class MixinTemplateWriter
{
    // The method of the mixin's type that returns the template.
    public const string DescribeName = "Describe";

    public static void Emit(Driver context, TypeDef type, MixinDeclaration mixin, string documentText)
    {
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, documentText);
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

        void Call(string name, params Cilica.IR.Value[] arguments) =>
            ir.CreateCallVirt(builderType.FindMethod(name), [ir.CreateLoad(template), .. arguments]);

        void Text(string name, string value) => Call(name, ConstString.Create(value));

        void Body(IReadOnlyList<TemplateFragment> fragments)
        {
            foreach (var fragment in fragments)
            {
                switch (fragment)
                {
                    case TemplateLiteral literal:
                        Text("Literal", literal.Text);
                        break;
                    case TemplateSelf:
                        Call("Self");
                        break;
                    case TemplateArgument argument:
                        Text("Argument", argument.Parameter);
                        break;
                    case TemplateMemberLoop loop when loop.Of is not null:
                        Call("MemberLoopOf", ConstInt.CreateI((int)KindOf(loop.Kind)), ConstString.Create(loop.Of));
                        Body(loop.Body);
                        Call("End");
                        break;
                    case TemplateMemberLoop loop:
                        Call("MemberLoop", ConstInt.CreateI((int)KindOf(loop.Kind)), ConstString.Create(loop.Separator));
                        Body(loop.Body);
                        Call("End");
                        break;
                    case TemplateTypeLoop typeLoop:
                        Call("TypeLoop", ConstString.Create(typeLoop.Name), ConstString.Create(typeLoop.Separator));
                        Body(typeLoop.Body);
                        Call("End");
                        break;
                    case TemplateMemberName name:
                        Call("MemberName", ConstInt.CreateI((int)KindOf(name.Kind)));
                        break;
                    case TemplateMemberType type:
                        Call("MemberType", ConstInt.CreateI((int)KindOf(type.Kind)));
                        break;
                    case TemplateElementType:
                        Call("ElementType");
                        break;
                    case TemplateRuleCode code:
                        Call("RuleCode", ConstString.Create(code.Side), ConstString.Create(code.Expression));
                        break;
                    case TemplateValue:
                        Call("Value");
                        break;
                    case TemplateQuoteBinding quote:
                        Call("Quote", ConstString.Create(quote.Name), ConstInt.CreateI(quote.IsConst ? 1 : 0));
                        Body(quote.Body);

                        if (quote.Graph is { } quoteGraph)
                            Node(quoteGraph, string.Empty);

                        Call("End");
                        break;
                    case TemplateSplice splice:
                        Text("Splice", splice.Name);
                        break;
                }
            }
        }

        // The graph of a member, node by node. A node opens with its kind, then its properties and its children follow,
        // and `EndGraph` closes it; a list and a node as a property carry the key of the property.
        void Node(TemplateSyntax node, string key)
        {
            Call("BeginNode", ConstString.Create(key), ConstString.Create(node.Kind));

            foreach (var pair in node.Properties)
                GraphEntry(pair.Value, pair.Key);

            foreach (var child in node.Children)
                Node(child, string.Empty);

            Call("EndGraph");
        }

        void GraphEntry(SyntaxValue value, string key)
        {
            switch (value)
            {
                case PrimitiveValue primitive:
                    var (type, text) = GraphPrimitives.ToText(primitive.Value);
                    Call("PrimitiveValue", ConstString.Create(key), ConstString.Create(type), ConstString.Create(text));
                    break;
                case EnumValue enumValue:
                    Call("EnumValue", ConstString.Create(key), ConstString.Create(enumValue.EnumType),
                        ConstString.Create(enumValue.Member));
                    break;
                case NodeValue node:
                    Node(node.Node, key);
                    break;
                case ListValue list:
                    Call("BeginList", ConstString.Create(key), ConstString.Create(list.ElementType));

                    foreach (var item in list.Items)
                        GraphEntry(item, string.Empty);

                    Call("EndGraph");
                    break;
            }
        }

        Text("Name", model.Name);

        Call("Kinds", ConstInt.CreateI((int)KindsOf(mixin)));

        foreach (var typeParameter in model.TypeParameters)
            Text("TypeParameter", typeParameter);

        if (model.VariadicTypeParameter)
            Call("Variadic");

        // A default is written after the type parameters, named with its parameter, so a template without defaults is
        // unchanged.
        for (var index = 0; index < model.TypeParameters.Count; index++)
        {
            if (model.TypeParameterDefaults is { } defaults && index < defaults.Count && defaults[index] is { } text)
                Call("TypeParameterDefault", ConstString.Create(model.TypeParameters[index]), ConstString.Create(text));
        }

        foreach (var constraint in model.GenericConstraints ?? [])
            Call("TypeParameterConstraint", ConstString.Create(constraint));

        foreach (var parameter in model.Parameters)
        {
            Call("Parameter", ConstString.Create(parameter.Name), ConstString.Create(parameter.Type),
                ConstString.Create(MixinTemplateRenderer.Render(parameter.Default)));
        }

        foreach (var requirement in model.Requirements)
            Text("Requires", requirement);

        foreach (var include in model.Includes ?? [])
            Text("Includes", include);

        foreach (var implementation in model.Implementations)
            Text("Implements", implementation);

        foreach (var attribute in model.Attributes)
            Text("Attribute", attribute);

        foreach (var member in model.Members)
        {
            Call("Member", ConstInt.CreateI((int)KindOf(member.Kind)));
            Body(member.Body);

            if (member.Graph is { } graph)
                Node(graph, string.Empty);
        }

        // A rule is the code a `$code` placeholder needs; the block itself never becomes a member.
        foreach (var rule in model.Rules)
        {
            Call("Rule", ConstString.Create(rule.Side), ConstString.Create(string.Join(", ", rule.Types)));
            Body(rule.Code);

            if (rule.Graph is { } ruleGraph)
                Node(ruleGraph, string.Empty);

            Call("End");
        }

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

    private static MixinMemberKind KindOf(string kind) =>
        Enum.TryParse(kind, out MixinMemberKindName name) ? KindOf(name) : MixinMemberKind.Other;

    private static MixinMemberKind KindOf(MixinMemberKindName kind) => kind switch
    {
        MixinMemberKindName.Field => MixinMemberKind.Field,
        MixinMemberKindName.Property => MixinMemberKind.Property,
        MixinMemberKindName.Function => MixinMemberKind.Function,
        MixinMemberKindName.Indexer => MixinMemberKind.Indexer,
        MixinMemberKindName.Implementation => MixinMemberKind.Implementation,
        _ => MixinMemberKind.Other
    };
}