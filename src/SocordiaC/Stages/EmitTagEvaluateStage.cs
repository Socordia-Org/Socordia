using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Binding;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Collections.Immutable;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Stages;

// Emits the static `Evaluate` method of every tag declaration into the type the declaration was given. The condition
// is compiled into the method body; a consumer calls it for a runtime check and inspects it for a constant.
// A generic tag declaration (`tag not_empty<T>(value: IList<T>)`) makes the method generic the same way.
public sealed class EmitTagEvaluateStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var definition in TagTable.All.ToList())
        {
            if (definition.Declaration is not { } declaration || definition.TagType is not TypeDef type
                || definition.Condition is null)
            {
                continue;
            }

            Emit(context, type, definition, declaration);
        }

        return await next.Invoke(context);
    }

    private static void Emit(Driver context, TypeDef type, TagDefinition definition, TagDeclaration declaration)
    {
        var parameters = new Dictionary<string, TypeDesc>(StringComparer.Ordinal);
        var generics = new List<GenericParamType>();
        foreach (var name in declaration.TypeParameters)
        {
            var generic = Generic(generics.Count, name);
            generics.Add(generic);
            parameters[name] = generic;
        }

        var baseType = ResolvePattern(type.Module, type, declaration.BaseType, parameters);
        if (baseType is null)
        {
            declaration.BaseType.AddError($"Tag base type '{declaration.BaseType}' not found");
            return;
        }

        var method = type.CreateMethod("Evaluate", new TypeSig(PrimType.Bool),
            [new ParamDef(new TypeSig(baseType), declaration.ParameterName)],
            MethodAttributes.Public | MethodAttributes.Static,
            generics.Count == 0 ? null! : [.. generics]);

        method.Body = new MethodBody(method);
        var builder = new IRBuilder(method.Body.CreateBlock());
        var scope = new Scope(null);
        if (TagRules.IsValueType(baseType))
        {
            // A struct receiver such as `ImmutableArray<T>` reads its members through a reference, so the argument is
            // copied into a local whose address the member access can use.
            var local = method.Body.CreateVar(baseType, declaration.ParameterName);
            builder.CreateStore(local, method.Body.Args[0]);
            scope.Add(new VariableScopeItem { Name = declaration.ParameterName, Slot = local });
        }
        else
        {
            scope.Add(new ParameterScopeItem
            {
                Name = declaration.ParameterName,
                Arg = method.Body.Args[0],
                Parameter = method.Params[0]
            });
        }

        var bodyCompilation = new BodyCompilation(context, method, builder, scope) { RootScope = scope };
        var result = Utils.CreateValue(definition.Condition!, bodyCompilation, expected: PrimType.Bool);
        builder.Emit(new ReturnInst(result));
        method.ILBody = ILGenerator.GenerateCode(method.Body);

        definition.EvaluateMethod = method;
    }

    private static TypeDesc? ResolvePattern(ModuleDef module, TypeDef declaringType, TypeName pattern,
        IReadOnlyDictionary<string, TypeDesc> typeParameters)
    {
        // `GenericTypeName` derives from `SimpleTypeName`, so it is checked before a plain name.
        if (pattern is ArrayTypeName array)
        {
            var element = ResolvePattern(module, declaringType, array.ElementType, typeParameters);
            if (element is null || array.Dimensions != 1)
            {
                return null;
            }

            return array.IsMutable ? element.CreateArray() : ConversionRules.ImmutableArrayOf(element, module);
        }

        if (pattern is GenericTypeName generic)
        {
            if (!UsesTypeParameter(generic, typeParameters))
            {
                return Utils.GetTypeFromNodeImpl(pattern, declaringType, pattern, null, null);
            }

            var definition = Utils.FindGenericDefinition(module, generic, generic.GenericArguments.Count);
            if (definition is null)
            {
                return null;
            }

            var arguments = new List<TypeDesc>();
            foreach (var argument in generic.GenericArguments)
            {
                var resolved = ResolvePattern(module, declaringType, argument, typeParameters);
                if (resolved is null)
                {
                    return null;
                }

                arguments.Add(resolved);
            }

            return definition.GetSpec([.. arguments]);
        }

        if (pattern is SimpleTypeName simple && typeParameters.TryGetValue(simple.Name, out var parameter))
        {
            return parameter;
        }

        return Utils.GetTypeFromNodeImpl(pattern, declaringType, pattern, null, null);
    }

    private static bool UsesTypeParameter(TypeName pattern, IReadOnlyDictionary<string, TypeDesc> typeParameters)
    {
        // `GenericTypeName` derives from `SimpleTypeName`, so it is checked before a plain name.
        if (pattern is GenericTypeName generic)
        {
            return generic.GenericArguments.Any(argument => UsesTypeParameter(argument, typeParameters));
        }

        if (pattern is ArrayTypeName array)
        {
            return UsesTypeParameter(array.ElementType, typeParameters);
        }

        if (pattern is SimpleTypeName simple)
        {
            return typeParameters.ContainsKey(simple.Name);
        }

        return pattern.Children.OfType<TypeName>().Any(child => UsesTypeParameter(child, typeParameters));
    }

    private static GenericParamType Generic(int index, string name) =>
        new(index, true, name, GenericParameterAttributes.None, ImmutableArray<GenericParamConstraint>.Empty);
}
