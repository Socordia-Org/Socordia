using Socordia.CodeAnalysis;
using System.Reflection;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;

namespace SocordiaC.Compilation.Mixins;

// Reads the templates of the mixins a referenced library declares. Only the method the compiler wrote is called, so a
// library whose template cannot be read contributes no mixins instead of stopping the build.
public static class MixinTemplateReader
{
    private const string AttributeName = "Socordia.Core.CompilerService.MixinAttribute";

    public static IEnumerable<MixinTemplateModel> Read(IEnumerable<string> assemblyPaths, List<Message> messages)
    {
        foreach (var path in assemblyPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Assembly assembly;

            try
            {
                if (!File.Exists(path))
                    continue;

                assembly = ReferenceLoader.Load(path);
            }
            catch (Exception exception)
            {
                messages.Add(Message.Error($"The library '{Path.GetFileName(path)}' could not be read: "
                                           + $"{exception.Message}"));
                continue;
            }

            foreach (var type in ExportedTypes(assembly))
            {
                if (type.GetCustomAttributesData().All(data => data.AttributeType.FullName != AttributeName))
                    continue;

                if (DescribeOf(type) is not { } describe)
                {
                    messages.Add(Message.Error($"Mixin '{type.Name}' of '{assembly.GetName().Name}' carries no "
                                               + "template, it was built by an older compiler."));
                    continue;
                }

                MixinTemplate? template;

                try
                {
                    template = describe.Invoke(null, null) as MixinTemplate;
                }
                catch (Exception exception)
                {
                    messages.Add(Message.Error($"The template of mixin '{type.Name}' of '{assembly.GetName().Name}' "
                                               + $"could not be read: {(exception.InnerException ?? exception).Message}"));
                    continue;
                }

                if (template is not null)
                    yield return ModelOf(template);
            }
        }
    }

    private static MethodInfo? DescribeOf(Type type) =>
        type.GetMethod(MixinTemplateWriter.DescribeName, BindingFlags.Public | BindingFlags.Static, null,
            Type.EmptyTypes, null);

    private static IEnumerable<Type> ExportedTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    // The template as the expansion reads it. The model lives in the code analysis, which knows nothing of the runtime
    // types, so a mixin of a library is handled like one of the compilation.
    private static MixinTemplateModel ModelOf(MixinTemplate template) =>
        new(template.Name,
            template.TypeParameters,
            [.. MixinKindNames.Of(template.Kinds)],
            [.. template.Parameters.Select(parameter => new MixinParameterTemplate(parameter.Name, parameter.Type,
                Fragments(parameter.DefaultValue)))],
            template.Requirements,
            template.Implementations,
            template.Attributes,
            [.. template.Members.Select(member => new MixinMemberTemplate(member.Kind.ToString(),
                Fragments(member.Body), GraphOf(member.Graph)))],
            [.. template.Rules.Select(rule => new MixinRuleTemplate(rule.Side, rule.Types, Fragments(rule.Code),
                GraphOf(rule.Graph)))],
            [.. template.TypeParameterDefaults],
            [.. template.GenericConstraints],
            [.. template.Includes],
            template.VariadicTypeParameter);

    // The graph of a member, or null for a template without one and for a graph this compiler cannot build: an
    // assembly of another compiler version can name a node kind that does not exist here, and the member is then
    // rendered from its fragments.
    private static TemplateSyntax? GraphOf(GraphNode? graph)
    {
        if (graph is null)
            return null;

        try
        {
            var syntax = SyntaxOf(graph);

            return SyntaxDecoder.CanDecode(syntax) ? syntax : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException
                                              or FormatException or InvalidCastException)
        {
            return null;
        }
    }

    private static TemplateSyntax SyntaxOf(GraphNode node) =>
        new(node.Kind,
            [.. node.Properties.Select(property =>
                new KeyValuePair<string, SyntaxValue>(property.Key, ValueOf(property.Value)))],
            [.. node.Children.Select(SyntaxOf)]);

    private static SyntaxValue ValueOf(GraphValue value) => value switch
    {
        GraphPrimitive primitive => new PrimitiveValue(GraphPrimitives.FromText(primitive.Type ?? string.Empty,
            primitive.Text ?? string.Empty)),
        GraphEnum enumValue => new EnumValue(enumValue.EnumType, enumValue.Member),
        GraphNode node => new NodeValue(SyntaxOf(node)),
        GraphList list => new ListValue(list.ElementType, [.. list.Items.Select(ValueOf)]),
        _ => throw new NotSupportedException($"The graph value '{value.GetType().Name}' is not known.")
    };

    private static IReadOnlyList<TemplateFragment> Fragments(IEnumerable<Fragment> fragments) =>
        [.. fragments.Select(FragmentOf)];

    private static TemplateFragment FragmentOf(Fragment fragment) => fragment switch
    {
        Socordia.Core.CompilerService.Templates.Literal literal => new TemplateLiteral(literal.Text),
        Socordia.Core.CompilerService.Templates.SelfType => new TemplateSelf(),
        Socordia.Core.CompilerService.Templates.Argument argument => new TemplateArgument(argument.Parameter),
        Socordia.Core.CompilerService.Templates.MemberLoop loop =>
            new TemplateMemberLoop(NameOf(loop.Kind), loop.Separator, Fragments(loop.Body), loop.Of),
        Socordia.Core.CompilerService.Templates.TypeLoop typeLoop =>
            new TemplateTypeLoop(typeLoop.Name, typeLoop.Separator, Fragments(typeLoop.Body)),
        Socordia.Core.CompilerService.Templates.MemberName name => new TemplateMemberName(NameOf(name.Kind)),
        Socordia.Core.CompilerService.Templates.MemberType type => new TemplateMemberType(NameOf(type.Kind)),
        Socordia.Core.CompilerService.Templates.ElementType => new TemplateElementType(),
        Socordia.Core.CompilerService.Templates.RuleCode code => new TemplateRuleCode(code.Side, code.Expression),
        Socordia.Core.CompilerService.Templates.Value => new TemplateValue(),
        Socordia.Core.CompilerService.Templates.QuoteBinding quote =>
            new TemplateQuoteBinding(quote.Name, quote.IsConst, Fragments(quote.Body), GraphOf(quote.Graph)),
        Socordia.Core.CompilerService.Templates.Splice splice => new TemplateSplice(splice.Name),
        _ => new TemplateLiteral(string.Empty)
    };

    // The member kind of a template as the code analysis names it.
    private static MixinMemberKindName NameOf(MixinMemberKind kind) =>
        Enum.TryParse(kind.ToString(), out MixinMemberKindName name) ? name : MixinMemberKindName.Other;
}