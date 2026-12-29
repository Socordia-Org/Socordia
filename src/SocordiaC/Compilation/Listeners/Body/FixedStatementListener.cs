using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Compilation;
using Socordia.Semantics.Binding;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation.Listeners.Body;

// `fixed let p = array { ... }`: the array is held in a pinned local for the body, so the garbage collector cannot move it
// while `p` is in use. `p` is the address of the array's first element.
public class FixedStatementListener : Listener<BodyCompilation, AstNode, FixedStatement>
{
    protected override void ListenToNode(BodyCompilation context, FixedStatement node)
    {
        var array = Utils.CreateValue(node.Array, context);

        var arrayType = array.ResultType;
        if (arrayType is not ArrayType mutableArray && !ConversionRules.IsImmutableArray(arrayType, out _))
        {
            node.Array.AddError($"fixed needs an array, but '{arrayType}' is not one");
            return;
        }

        var pinned = context.Method.Body!.CreateVar(arrayType, node.Name + "__array");
        pinned.IsPinned = true;
        context.Builder.CreateStore(pinned, array);

        var element = context.Builder.CreateArrayAddr(context.Builder.CreateLoad(pinned),
            ConstInt.CreateI(0), ElementOf(arrayType), false, false);

        // A mutable array gives a plain pointer; an immutable array gives a ReadonlyPointer<T>, which has no setter.
        TypeDesc bound = ConversionRules.IsImmutableArray(arrayType, out var immutableElement)
            ? ReadonlyPointerOf(immutableElement, context)
            : ElementOf(arrayType).CreatePointer();

        var pointer = context.Method.Body.CreateVar(bound, node.Name);
        context.Builder.CreateStore(pointer, bound is PointerType ? element : WrapReadonly(element, bound, context));

        var bodyScope = context.Scope.CreateChildScope();
        bodyScope.IsBlockScope = true;
        var bodyContext = context with { Scope = bodyScope };

        if (!bodyScope.Add(new VariableScopeItem { Slot = pinned, Name = node.Name + "__array" }))
        {
            node.AddError($"The name '{node.Name}' is already declared");
            return;
        }

        if (!bodyScope.Add(new VariableScopeItem { Slot = pointer, Name = node.Name }))
        {
            node.AddError($"The name '{node.Name}' is already declared");
            return;
        }

        BodyCompilation.ListenWithLocation(bodyContext, node.Body);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, FixedStatement node)
    {
        return false;
    }

    private static TypeDesc ElementOf(TypeDesc arrayType) => arrayType switch
    {
        ArrayType mutable => mutable.ElemType,
        _ when ConversionRules.IsImmutableArray(arrayType, out var element) => element,
        _ => throw new InvalidOperationException($"'{arrayType}' is not an array")
    };

    // `ReadonlyPointer<T>` from Socordia.Base, specialized over the element type.
    private static TypeDesc ReadonlyPointerOf(TypeDesc element, BodyCompilation context)
    {
        var definition = context.Driver.Compilation.Module.Resolver.FindType("Socordia.Base.Values.ReadonlyPointer`1")
            ?? throw new InvalidOperationException("Socordia.Base is not referenced, so fixed cannot bind a ReadonlyPointer");

        return definition.GetSpec(new GenericContext([element], []));
    }

    // Builds the read-only wrapper over the element pointer by calling its constructor.
    private static Value WrapReadonly(Value pointer, TypeDesc wrapper, BodyCompilation context)
    {
        var constructor = ((TypeSpec)wrapper).Methods.FirstOrDefault(method => method.IsConstructor
            && method.ParamSig.Count == 2);

        return context.Builder.CreateNewObj(constructor!, pointer);
    }
}
