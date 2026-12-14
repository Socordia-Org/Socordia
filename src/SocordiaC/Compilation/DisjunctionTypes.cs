using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.TypeNames;
using System.Reflection;
using Socordia.Compilation;
using Cilica.IR;
using Cilica.IR.Utils;
using SocordiaC.Compilation.Listeners.Body;
using Cilica.CodeGen.Cil;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation;

// The anonymous union `string | i32`. Its members decide its identity: the member names are sorted and made distinct, so
// `i32 | string` and `string | i32` are the same type, and every use with the same members finds the one type the module
// already holds. A type that is not there yet is created once, the way a declared `union` is.
public static class DisjunctionTypes
{
    private const string Namespace = "Socordia.Anonymous";

    // The name of the type for these members, such as `Union$i32|string`.
    public static string NameOf(IEnumerable<string> memberNames) =>
        "Union$" + string.Join("|", memberNames.Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal));

    // The type for the members, created on first use. Null when a member type cannot be resolved.
    public static TypeDef? GetOrCreate(DisjunctionTypeName disjunction, TypeDef containingType)
    {
        var members = new List<TypeDesc>();
        foreach (var member in disjunction.Members)
        {
            var type = Utils.GetTypeFromNode(member, containingType);
            if (type is null)
            {
                disjunction.AddError($"Type '{member}' not found");
                return null;
            }

            members.Add(type);
        }

        var module = containingType.Module;
        var name = NameOf(members.Select(m => m.Name));

        if (module.FindType(Namespace, name, includeExports: false, throwIfNotFound: false) is { } existing)
        {
            return existing;
        }

        var objectType = module.Resolver.SysTypes.Object;
        var created = module.CreateType(Namespace, name,
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            containingType.Module.Resolver.SysTypes.ValueType, []);

        created.GetCustomAttribs(false).Add(new CustomAttrib(
            module.Resolver.Import(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)).FindMethod(".ctor")));
        created.GetCustomAttribs(false).Add(new CustomAttrib(
            module.Resolver.Import(typeof(System.Runtime.CompilerServices.UnionAttribute)).FindMethod(".ctor")));

        var value = created.CreateField("<Value>k__BackingField", new TypeSig(objectType), FieldAttributes.Private);

        // `public object? Value { get; }`: the getter returns the value the union holds, the same as a declared union.
        var getter = created.CreateMethod("get_Value", new TypeSig(objectType), [new ParamDef(new TypeSig(created.CreateByref()), "this")],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig);
        getter.Body = new MethodBody(getter);
        var reader = new IRBuilder(getter.Body.CreateBlock());
        reader.CreateReturn(reader.CreateFieldLoad(value, getter.Body.Args[0]));
        getter.ILBody = ILGenerator.GenerateCode(getter.Body);
        // One constructor per member: it takes the member and stores it in the value field, boxing a value type.
        foreach (var member in members)
        {
            var parameter = new ParamDef(new TypeSig(member), "value");
            var ctor = created.CreateMethod(".ctor", new TypeSig(PrimType.Void),
                [new ParamDef(new TypeSig(created.CreateByref()), "this"), parameter],
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);

            ctor.Body = new MethodBody(ctor);
            var builder = new IRBuilder(ctor.Body.CreateBlock());
            Value stored = member.IsValueType ? builder.CreateBox(member, ctor.Body.Args[1]) : ctor.Body.Args[1];
            builder.CreateFieldStore(value, ctor.Body.Args[0], stored);
            builder.CreateReturn();
            ctor.ILBody = ILGenerator.GenerateCode(ctor.Body);
        }

        return created;
    }

    // True for a type this compiler created as a disjunction, so a value can be wrapped into it.
    public static bool IsUnion(TypeDef type) => type.Namespace == Namespace && type.Name.StartsWith("Union$", StringComparison.Ordinal);

    // True when the value's type is one of the members the union was made from, which is a constructor of the union.
    public static bool Accepts(TypeDef union, TypeDesc from) =>
        union.Methods.Any(method => method.IsConstructor && method.ParamSig.Count == 2 && method.ParamSig[1].Type == from);

    // Calls the constructor that takes the value's type, so the value becomes the union.
    public static Value Wrap(TypeDef union, Value value, BodyCompilation compilation)
    {
        var constructor = union.Methods.First(method => method.IsConstructor && method.ParamSig.Count == 2
            && method.ParamSig[1].Type == value.ResultType);

        return compilation.Builder.CreateNewObj(constructor, [value]);
    }
}
