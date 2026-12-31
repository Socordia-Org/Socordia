using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation;

public class CommonIR
{
    // The fields the generated constructor takes: the ones the type declares, without the fields the compiler created
    // for an auto property (`<Name>k__BackingField`) and without internal state, whose name starts with `__`.
    private static IReadOnlyList<FieldDesc> OwnInstanceFields(TypeDesc type) =>
        [.. type.Fields.Where(field => !field.IsStatic && !IsGeneratedBackingField(field.Name)
                                       && !IsInternalField(field.Name))];

    public static bool IsInternalField(string name) => name.StartsWith("__", StringComparison.Ordinal);

    private static bool IsObjectOrValueType(TypeDesc? type) =>
        type is TypeDefOrSpec declared && declared.Namespace == "System"
        && (declared.Name == "Object" || declared.Name == "ValueType");

    public static bool IsGeneratedBackingField(string name) =>
        name.StartsWith('<') && name.EndsWith(">k__BackingField", StringComparison.Ordinal);

    public static MethodDef GenerateCtor(TypeDef type)
    {
        // Structs are initialized through a managed pointer to `this`, classes through the reference. A generic type
        // takes the spec with its own parameters as the type of `this`.
        var self = type.SelfType();
        var thisType = type.IsValueType ? new TypeSig(self.CreateByref()) : new TypeSig(self);
        var parameters = new List<ParamDef> { new(thisType, "this") };

        // A field the compiler created for an auto property is not part of the constructor: the property is how its
        // value is reached, so it must not show up in `Type::new(...)`.
        var ownFields = OwnInstanceFields(self);
        foreach (var field in ownFields)
        {
            parameters.Add(new ParamDef(new TypeSig(field.Type), field.Name));
        }

        var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void), [.. parameters],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        ctor.Body = new MethodBody(ctor);

        var irBuilder = new IRBuilder(ctor.Body.CreateBlock());

        var selfFields = self.Fields;
        for (var index = 0; index < ownFields.Count; index++)
        {
            var arg = ctor.Body.Args[1 + index];
            irBuilder.CreateFieldStore(selfFields.First(field => field.Name == ownFields[index].Name),
                ctor.Body.Args[0], arg);
        }

        irBuilder.Emit(new ReturnInst());

        ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);

        return ctor;
    }

    public static void GenerateEmptyCtor(TypeDef type)
    {
        // Structs are initialized through a managed pointer to `this`, classes through the reference. A generic type
        // takes the spec with its own parameters as the type of `this`.
        var self = type.SelfType();
        var thisType = type.IsValueType ? new TypeSig(self.CreateByref()) : new TypeSig(self);
        var parameters = new List<ParamDef> { new(thisType, "this") };

        // CreateMethod compares the new signature with the receiver counted as a parameter and the existing ones without
        // it, so the empty constructor would clash with `constructor(original: SELF)`. The caller has already checked that
        // no constructor with the receiver alone exists, so the method is added without that comparison.
        var ctor = new MethodDef(type, new TypeSig(PrimType.Void), [.. parameters], ".ctor",
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
            MethodImplAttributes.IL, null);
        type.Methods.Add(ctor);
        ctor.Body = new MethodBody(ctor);
        var irBuilder = new IRBuilder(ctor.Body.CreateBlock());

        if (!type.IsValueType && self.BaseType is TypeDefOrSpec baseType && !IsObjectOrValueType(baseType))
        {
            var constructors = baseType.Methods.Where(method => method.IsConstructor && !method.IsStatic).ToList();
            var baseCtor = constructors.FirstOrDefault(method => method.ParamSig.Count == 1)
                           ?? constructors.OrderBy(method => method.ParamSig.Count).FirstOrDefault();
            if (baseCtor is not null)
            {
                var arguments = new List<Value> { ctor.Body.Args[0] };
                for (var index = 1; index < baseCtor.ParamSig.Count; index++)
                {
                    arguments.Add(irBuilder.CreateDefaultOf(baseCtor.ParamSig[index].Type));
                }

                irBuilder.CreateCall(baseCtor, [.. arguments]);
            }
        }

        irBuilder.Emit(new ReturnInst());

        ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);
    }
}