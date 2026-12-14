using Cilica.AsmIO;
using MrKWatkins.Ast;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Compilation;

namespace SocordiaC.Compilation;

// Composite units such as Km_Per_H have no declaration. For each composite name this creates a UnitDeclaration
// with f64 as the raw type, attached next to the first node that uses it, so it resolves in the same namespace.
public static class CompositeUnitCollector
{
    private const string RawType = "f64";

    public static List<(AstNode Parent, UnitDeclaration Unit)> Collect(IEnumerable<AstNode> roots)
    {
        var names = new HashSet<string>();
        var result = new List<(AstNode, UnitDeclaration)>();

        foreach (var root in roots)
        {
            foreach (var node in root.ThisAndDescendents)
            {
                var (name, written) = node switch
                {
                    UnitLiteral literal => (literal.Unit, literal.WrittenUnit),
                    UnitTypeName unitType => (unitType.Unit.Name, unitType.WrittenUnit),
                    _ => (null, null),
                };

                // A written product names a type that no declaration carries: `m*m` is `M2`, `km/h` is `Km_Per_H`. A name
                // that is only written (`m²`, `m2`) is the name of a unit that has to be declared.
                if (name is not null && IsComposite(written) && names.Add(name))
                {
                    // Declarations only belong at the top level, so attach to the root's declaration list
                    // (the tree's RootBlock), never inside a function body.
                    result.Add((root, new UnitDeclaration(name, new SimpleTypeName(RawType))));
                }
            }
        }

        return result;
    }

    private static bool IsComposite(string? writtenUnit) =>
        writtenUnit is not null && (writtenUnit.Contains('*') || writtenUnit.Contains('/'));

    // The type two units compose into when they are multiplied: `m * m` is `M2` (the square `m²`), the name a literal
    // `m*m` builds. The product and a declared `unit m² of f64;` are therefore the same type. A type that no source
    // names is created here; the name follows from the two operands alone, so the order of the bodies does not matter.
    public static TypeDef Compose(Driver context, AstNode origin, TypeDef left, TypeDef right)
    {
        var name = ParsingUtils.CompositeUnitName([WrittenName(left), WrittenName(right)], ["*"]);
        var module = context.Compilation.Module;
        var ns = Utils.DocumentNamespaceOf(context, origin);

        // A square may already exist: the base library declares `cm²`, so `cm * cm` is that unit and keeps its rules.
        var type = module.FindType(ns, name)
                   ?? module.TypeDefs.FirstOrDefault(candidate => candidate.Name == name)
                   ?? Utils.FindInReferencesPublic(module, origin, name);
        if (type is not null)
        {
            return type;
        }

        type = UnitTypeFactory.Create(context, ns, name, name, new SimpleTypeName(RawType));
        type.AddCompilerGeneratedAttribute(context.Compilation);

        return type;
    }

    // The unit as it is written, which is what a composite name is built from: the type `M` is the unit `m` and
    // `KiloWatt` is `kW`, so `m * kW` builds the same name as the literal `m*kW`.
    private static string WrittenName(TypeDef unit)
    {
        var name = unit.Fields.FirstOrDefault(field => field.IsStatic && field.Name == "Name")?.DefaultValue;

        return name as string ?? unit.Name;
    }
}
