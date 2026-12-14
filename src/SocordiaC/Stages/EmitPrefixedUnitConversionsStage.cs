using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Compilation;
using SocordiaC.Compilation;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Stages;

// Emits the conversion rules of the units the prefix pass synthesized. A prefix is a factor, so a rule needs no source:
// `kW` reaches `W` by dividing by the factor of Kilo and comes back by multiplying with it.
//
// This runs after the types are collected, because the rule has to name the unit the prefix is put on, and that may be
// a declared unit of this module. It still runs before any body is compiled, so a body finds every rule it needs.
public class EmitPrefixedUnitConversionsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var module = context.Compilation.Module;

        foreach (var unit in context.PrefixedUnits.Created)
        {
            var prefixed = module.FindType(unit.Namespace, unit.TypeName);
            var rest = FindUnit(context, unit);

            if (prefixed is null || rest is null)
            {
                unit.Origin.AddError($"The prefixed unit '{unit.Name}' cannot be converted: the unit '{unit.RestName}' is not found");
                continue;
            }

            var globals = context.GetGlobalsType(unit.Namespace);

            // `to`: the rest unit divided by the prefix factor is the prefixed unit. `from`: the way back.
            Emit(context, globals, rest, prefixed, "ConvertTo" + unit.TypeName, divide: true, unit.Factor);
            Emit(context, globals, prefixed, rest,
                $"ConvertTo{ParsingUtils.ToPascalCase(unit.RestName)}From{unit.TypeName}", divide: false, unit.Factor);
        }

        return await next.Invoke(context);
    }

    // The unit the prefix is put on, `W` for `kW`. It is a declared unit of this module or one of a reference.
    private static TypeDef? FindUnit(Driver context, PrefixedUnit unit)
    {
        var module = context.Compilation.Module;
        var name = ParsingUtils.ToPascalCase(unit.RestName);

        return module.FindType(unit.Namespace, name)
               ?? module.TypeDefs.FirstOrDefault(type => type.Name == name)
               ?? Utils.FindInReferencesPublic(module, unit.Origin, name);
    }

    private static void Emit(Driver context, TypeDef globals, TypeDef source, TypeDef target, string name, bool divide,
        double factor)
    {
        // The name starts with ConvertTo, which is what the conversion search looks for. The reverse rule carries the
        // name of its target too, so `km` and `mm` never share one method name.
        var method = globals.CreateMethod(name, new TypeSig(target), [new ParamDef(new TypeSig(source), "x")],
            MethodAttributes.Static | MethodAttributes.Public);
        method.AddCompilerGeneratedAttribute(context.Compilation);
        method.Body = new MethodBody(method);

        var ir = new IRBuilder(method.Body.CreateBlock());

        var sourceValue = source.Fields.Single(field => field.Name == "value__");
        var targetValue = target.Fields.Single(field => field.Name == "value__");

        var raw = ir.CreateFieldLoad(sourceValue, method.Body.Args[0]);

        // Both units of a family are backed by the same number, but a family declared with another one still converts.
        if (raw.ResultType.Kind != targetValue.Type.Kind)
        {
            raw = ir.Emit(new ConvertInst(raw, targetValue.Type));
        }

        // The operands of the arithmetic carry the type of the value field, the way a unit literal widens its number.
        var constant = ir.Emit(new ConvertInst(ConstFloat.CreateD(factor), targetValue.Type));
        var scaled = divide ? ir.CreateFDiv(raw, constant) : ir.CreateMul(raw, constant);

        var result = ir.CreateNewObj(target.FindMethod(".ctor"), scaled);
        ir.Emit(new ReturnInst(result));

        method.ILBody = ILGenerator.GenerateCode(method.Body);
    }
}
