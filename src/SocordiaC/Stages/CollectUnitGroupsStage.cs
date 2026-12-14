using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Compilation;
using SocordiaC.Compilation;

namespace SocordiaC.Stages;

// Collects the unit groups of the module and resolves the unit names that carry a prefix, before any type of the module
// is collected. A signature may therefore name `kW` and a body may write `12<kW>` without a declaration, and the group
// names are known already when the units are created.
//
// The prefix is split only inside a `prefixed` unit group: the rest of the name has to be a member of one. That keeps
// `min` (Milli + `in`) a unit of its own, and a declared unit always wins over the synthesized one.
//
// The pass creates the types. The conversion rules follow in EmitPrefixedUnitConversionsStage, because a rule has to
// name the unit the prefix is put on, and that type does not exist yet.
public class CollectUnitGroupsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var declared = new HashSet<string>(StringComparer.Ordinal);

        // The names in source order, so two uses of one name resolve deterministically.
        var uses = new List<(string Name, AstNode Node)>();

        foreach (var tree in context.Trees)
        {
            foreach (var node in tree.Declarations.ThisAndDescendents)
            {
                switch (node)
                {
                    // The base unit carries the group name into the assembly, so `let m: mass` works wherever the module
                    // is imported. The members of a `prefixed` group accept a prefix in front of their name.
                    case UnitGroupDeclaration group:
                        context.UnitGroups.Add((group.Name, group.BaseUnit));

                        if (!group.Prefixed)
                        {
                            break;
                        }

                        foreach (var unit in group.Units)
                        {
                            context.PrefixedUnits.MarkMember(context.GetNamespaceOf(group), unit);
                        }

                        break;

                    case UnitDeclaration unit:
                        declared.Add(unit.Name);
                        break;

                    case UnitLiteral literal:
                        uses.Add((literal.WrittenUnit, literal));
                        break;

                    case UnitTypeName unitType:
                        uses.Add((unitType.WrittenUnit, unitType));
                        break;
                }
            }
        }

        foreach (var (name, node) in uses)
        {
            Resolve(context, declared, name, node);
        }

        return await next.Invoke(context);
    }

    private static void Resolve(Driver context, HashSet<string> declared, string writtenName, AstNode node)
    {
        var name = ParsingUtils.NormalizeUnitName(writtenName);

        // A written product or quotient belongs to the composite collector; a prefixed name is a single unit.
        if (name.Contains('*') || name.Contains('/') || name.Contains("_Per_") || name.Contains("_Times_"))
        {
            return;
        }

        // A unit that is declared, or that a referenced library provides, keeps its own type.
        if (declared.Contains(name) || FindType(context, node, ParsingUtils.ToPascalCase(name)) is not null)
        {
            return;
        }

        if (!UnitPrefixes.TryDecompose(name, out var prefix, out var rest) || !AcceptsPrefixes(context, node, rest))
        {
            return;
        }

        var typeName = UnitPrefixes.PrefixedTypeName(prefix, rest);
        var ns = Utils.DocumentNamespaceOf(context, node);

        // Two names that would build the same type are a conflict, not a merge: `kW` and `kwatt` both become
        // `KiloWatt`, and silently reading one unit for the other would hide the mistake.
        if (context.PrefixedUnits.TryGetUnit(ns, typeName, out var existing))
        {
            if (existing != name)
            {
                node.AddError($"The prefixed unit '{name}' would be the type '{typeName}', which '{existing}' already is");
            }

            return;
        }

        // A type of that name that is written out wins, whether it is a declared unit or another type of the module.
        if (FindType(context, node, typeName) is not null)
        {
            return;
        }

        var type = UnitTypeFactory.Create(context, ns, typeName, name, new SimpleTypeName("f64"));
        type.AddCompilerGeneratedAttribute(context.Compilation);

        context.PrefixedUnits.Add(new PrefixedUnit(name, typeName, ns, rest, prefix.Factor, node));
    }

    // The unit the prefix is put on accepts prefixes when it is a member of a `prefixed` group of this compilation, or
    // a unit of a referenced library whose type carries the annotation that library emitted.
    private static bool AcceptsPrefixes(Driver context, AstNode node, string rest)
    {
        if (context.PrefixedUnits.IsMember(rest))
        {
            return true;
        }

        var type = Utils.FindInReferencesPublic(context.Compilation.Module, node, ParsingUtils.ToPascalCase(rest));

        return type is not null && type.AcceptsUnitPrefixes();
    }

    // A type of the module or of a reference, looked up the way the compiler looks a name up: in the namespace of the
    // use, then anywhere in the module, then in the imported references.
    private static TypeDef? FindType(Driver context, AstNode node, string typeName)
    {
        var module = context.Compilation.Module;

        return module.FindType(Utils.DocumentNamespaceOf(context, node), typeName)
               ?? module.TypeDefs.FirstOrDefault(type => type.Name == typeName)
               ?? Utils.FindInReferencesPublic(module, node, typeName);
    }
}