using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Core.CompilerService;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC.Stages;

// Registers every tag before types are resolved: the standard tags are read from the types a referenced Socordia.Base
// emitted, and each `tag` declaration of this program becomes a type of its own with a TagAttribute. So a type may use
// a tag declared below it, and another compilation can read the tag from the metadata.
public sealed class CollectTagsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var definition in TagMetadataReader.Read(context, Utils.ReferenceAssemblies, context.Messages))
        {
            TagTable.TryRegister(definition, out _);
        }

        var isBaseLibrary = string.Equals(context.Settings.RootNamespace, "Socordia.Base", StringComparison.Ordinal);
        var local = new List<(TagDefinition Definition, TagDeclaration Declaration)>();

        foreach (var tree in context.Trees)
        {
            foreach (var declaration in tree.Declarations.Children.OfType<TagDeclaration>())
            {
                if (!isBaseLibrary && TagTable.HasStandard(declaration.Name))
                {
                    declaration.AddError($"Tag '{declaration.Name}' is a standard tag and cannot be declared again");
                    continue;
                }

                if (!TagConditionEvaluator.IsSupported(declaration.Condition, declaration.ParameterName))
                {
                    declaration.Condition.AddError(
                        "A tag condition must be a comparison, arithmetic or boolean expression of its value parameter");
                }

                StandardTagKind? standardKind = isBaseLibrary
                    && StandardTags.IsStandardDeclaration(declaration.Name, declaration.BaseType, out var kind)
                    ? kind
                    : null;

                var definition = new TagDefinition
                {
                    Name = declaration.Name,
                    ParameterName = declaration.ParameterName,
                    TypeParameters = declaration.TypeParameters,
                    BaseTypeName = declaration.BaseType,
                    Condition = declaration.Condition,
                    Declaration = declaration,
                    StandardKind = standardKind
                };

                if (!TagTable.TryRegister(definition, out var existing))
                {
                    declaration.AddError(existing?.IsStandard == true
                        ? $"Tag '{declaration.Name}' is a standard tag and cannot be declared again"
                        : $"Tag '{declaration.Name}' is already declared for this base type");
                    continue;
                }

                local.Add((definition, declaration));
            }
        }

        foreach (var group in local.GroupBy(item => item.Definition.Name))
        {
            var first = group.First();
            var ns = context.GetNamespaceOf(first.Declaration);
            var typeName = StandardTags.TypeNameOf(first.Definition.Name);

            if (context.Compilation.Module.FindType(ns, typeName) is not null)
            {
                foreach (var item in group)
                {
                    item.Declaration.AddError($"A type named '{typeName}' already exists");
                }

                continue;
            }

            var type = context.Compilation.Module.CreateType(ns, typeName,
                TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);

            foreach (var item in group)
            {
                item.Definition.TagType = type;
                type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<TagAttribute>(
                    item.Definition.Name, item.Declaration.BaseType.ToString(), item.Declaration.ParameterName,
                    string.Join(",", item.Definition.TypeParameters)));
            }
        }

        return await next.Invoke(context);
    }
}
