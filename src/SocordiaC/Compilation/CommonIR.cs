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

    // The setters of the properties a type declares, which the generated constructor takes as parameters.
    private static IReadOnlyList<MethodDesc> OwnSetters(TypeDesc type) =>
        [.. type.Methods.Where(method => method.Name.StartsWith("set_", StringComparison.Ordinal)
                                         && !method.IsStatic && method.ParamSig.Count == 2
                                         && IsPropertySetter(type, method))];

    // A setter counts only when the type declares a property of its name, so an indexer's set_Item or a method named
    // like a setter does not join the constructor.
    private static bool IsPropertySetter(TypeDesc type, MethodDesc setter) =>
        (type is TypeDef declared ? declared : (type as TypeSpec)?.Definition) is { } definition
        && definition.Properties.Any(property => property.Name == PropertyNameOf(setter));

    private static string PropertyNameOf(MethodDesc setter) => setter.Name["set_".Length..];

    public static bool IsInternalField(string name) => name.StartsWith("__", StringComparison.Ordinal);

    private static bool IsObjectOrValueType(TypeDesc? type) =>
        type is TypeDefOrSpec declared && declared.Namespace == "System"
        && (declared.Name == "Object" || declared.Name == "ValueType");

    // The constructor a derived generated constructor has to call. A field constructor is preferred, so the inherited
    // fields are initialized in order, then a parameterless one, then the shortest remaining signature.
    private static MethodDesc? BaseConstructorFor(TypeDefOrSpec baseType)
    {
        var constructors = baseType.Methods.Where(method => method.IsConstructor && !method.IsStatic).ToList();
        if (constructors.Count == 0)
        {
            return null;
        }

        var fields = OwnInstanceFields(baseType);
        return constructors.FirstOrDefault(method => method.ParamSig.Count == fields.Count + 1
                                                     && fields.Select(field => field.Type)
                                                         .SequenceEqual(method.ParamSig.Skip(1).Select(p => p.Type)))
               ?? constructors.FirstOrDefault(method => method.ParamSig.Count == 1)
               ?? constructors.OrderBy(method => method.ParamSig.Count).First();
    }

    // A derived class whose base constructor takes parameters needs a generated field constructor as well, even when
    // it declares no field of its own.
    public static bool NeedsFieldsConstructor(TypeDef type)
    {
        var self = type.SelfType();
        if (OwnInstanceFields(self).Count > 0)
        {
            return true;
        }

        if (type.IsValueType || self.BaseType is not TypeDefOrSpec baseType || IsObjectOrValueType(baseType))
        {
            return false;
        }

        return BaseConstructorFor(baseType) is { ParamSig.Count: > 1 };
    }

    public static bool IsGeneratedBackingField(string name) =>
        name.StartsWith('<') && name.EndsWith(">k__BackingField", StringComparison.Ordinal);

    public static MethodDef GenerateCtor(TypeDef type)
    {
        // Structs are initialized through a managed pointer to `this`, classes through the reference. A generic type
        // takes the spec with its own parameters as the type of `this`.
        var self = type.SelfType();
        var thisType = type.IsValueType ? new TypeSig(self.CreateByref()) : new TypeSig(self);
        var parameters = new List<ParamDef> { new(thisType, "this") };

        // The generated constructor repeats the parameters of the base constructor and then takes the fields of this
        // type, so constructing the derived value also constructs its base.
        MethodDesc? baseCtor = null;
        var inheritedParameters = new List<(string Name, TypeDesc Type)>();
        if (!type.IsValueType && self.BaseType is TypeDefOrSpec baseType && !IsObjectOrValueType(baseType))
        {
            baseCtor = BaseConstructorFor(baseType);
            if (baseCtor is not null)
            {
                var baseFields = OwnInstanceFields(baseType);
                for (var index = 1; index < baseCtor.ParamSig.Count; index++)
                {
                    var parameterType = baseCtor.ParamSig[index].Type;
                    var name = index - 1 < baseFields.Count && baseFields[index - 1].Type == parameterType
                        ? baseFields[index - 1].Name
                        : $"baseArg{index - 1}";
                    inheritedParameters.Add((name, parameterType));
                }
            }
        }

        foreach (var (name, parameterType) in inheritedParameters)
        {
            parameters.Add(new ParamDef(new TypeSig(parameterType), name));
        }

        // A field the compiler created for an auto property is not part of the constructor: the property is how its
        // value is reached, so it must not show up in `Type::new(...)`.
        var ownFields = OwnInstanceFields(self);
        foreach (var field in ownFields)
        {
            parameters.Add(new ParamDef(new TypeSig(field.Type), field.Name));
        }

        // A property with a setter takes its value as a parameter too, so Type::new(...) sets it like a field.
        var ownSetters = OwnSetters(self);
        foreach (var setter in ownSetters)
        {
            parameters.Add(new ParamDef(setter.ParamSig[1], PropertyNameOf(setter)));
        }

        var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void), [.. parameters],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        ctor.Body = new MethodBody(ctor);

        var irBuilder = new IRBuilder(ctor.Body.CreateBlock());

        if (baseCtor is not null)
        {
            var baseArguments = new List<Value> { ctor.Body.Args[0] };
            for (var index = 0; index < inheritedParameters.Count; index++)
            {
                baseArguments.Add(ctor.Body.Args[1 + index]);
            }

            irBuilder.CreateCall(baseCtor, [.. baseArguments]);
        }

        var selfFields = self.Fields;
        for (var index = 0; index < ownFields.Count; index++)
        {
            var arg = ctor.Body.Args[1 + inheritedParameters.Count + index];
            irBuilder.CreateFieldStore(selfFields.First(field => field.Name == ownFields[index].Name),
                ctor.Body.Args[0], arg);
        }

        // The setters of the properties store the values, so the properties run their own code as they do in set.
        for (var index = 0; index < ownSetters.Count; index++)
        {
            var arg = ctor.Body.Args[1 + inheritedParameters.Count + ownFields.Count + index];
            irBuilder.CreateCall(ownSetters[index], [ctor.Body.Args[0], arg]);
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

        if (!type.IsValueType && self.BaseType is TypeDefOrSpec baseType && !IsObjectOrValueType(baseType)
            && BaseConstructorFor(baseType) is { ParamSig.Count: 1 } baseCtor)
        {
            irBuilder.CreateCall(baseCtor, [ctor.Body.Args[0]]);
        }

        irBuilder.Emit(new ReturnInst());

        ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);
    }
}