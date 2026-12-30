using System.Reflection;
using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation;

// Member access, indexing, calls and object creation.
public sealed partial class ExpressionTreeLowering
{
    private const BindingFlags AllMembers = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                                            | BindingFlags.NonPublic;

    // The .NET definition of a primitive type, which declares its members.
    private TypeDesc Definition(TypeDesc type) =>
        type is PrimType primitive ? resolver.SysTypes.GetPrimitiveDef(primitive.Kind) : type;

    private TreeNode? BuildAccess(BinaryOperatorExpression access)
    {
        var receiver = Build(access.Left);
        if (receiver is null)
        {
            return null;
        }

        return access.Right switch
        {
            Identifier member => Member(receiver, member.Name, member),
            CallExpression call => CallMethod(receiver, call),
            IndexExpression { Array: Identifier member } index => Member(receiver, member.Name, member) is { } array
                ? BuildIndex(array, index.Indices.ToList(), index)
                : null,
            _ => Unsupported(access.Right)
        };
    }

    private TreeNode? Member(TreeNode receiver, string name, AstNode at)
    {
        if (receiver.Type is ArrayType && name == "Length")
        {
            return new TreeNode(Factory("ArrayLength", "Expression", receiver.Tree), PrimType.Int32);
        }

        if (Utils.FindFieldInHierarchy(Definition(receiver.Type), name) is { } field)
        {
            Used(field, at);
            return new TreeNode(Factory("Field", "Expression,String", receiver.Tree, ConstString.Create(name)),
                field.Type);
        }

        if (Utils.InstanceMethods(Definition(receiver.Type)).FirstOrDefault(method => method.Name == "get_" + name
                && method.ParamSig.Count == 1) is { } getter)
        {
            Used(getter, at);
            return new TreeNode(Factory("Property", "Expression,String", receiver.Tree, ConstString.Create(name)),
                getter.ReturnType);
        }

        at.AddError($"The type '{receiver.Type.Name}' has no member '{name}'");
        return null;
    }

    private TreeNode? StaticMember(TypeDesc owner, string name, AstNode at)
    {
        if (Utils.FindFieldInHierarchy(owner, name) is { IsStatic: true } field)
        {
            Used(field, at);
            return new TreeNode(Factory("Field", "Expression,Type,String", ConstNull.Create(), TypeOfValue(owner),
                ConstString.Create(name)), field.Type);
        }

        if (Utils.FindStaticGetter(owner, name, at) is { } getter)
        {
            Used(getter, at);
            return new TreeNode(Factory("Property", "Expression,Type,String", ConstNull.Create(), TypeOfValue(owner),
                ConstString.Create(name)), getter.ReturnType);
        }

        at.AddError($"The name '{name}' cannot be used in an expression tree");
        return null;
    }

    private TreeNode? BuildStaticAccess(BinaryOperatorExpression access)
    {
        if (Utils.ResolveTypeName(access.Left, compilation) is not { } owner)
        {
            return Unsupported(access);
        }

        return access.Right switch
        {
            CallExpression { Callee.Name: "new" } creation => BuildNew(owner, creation),
            CallExpression call => CallStatic(owner, call),
            Identifier when owner is TypeDef { IsEnum: true } => Snapshot(Utils.CreateValue(access, compilation)),
            Identifier member => StaticMember(owner, member.Name, member),
            _ => Unsupported(access)
        };
    }

    private TreeNode? BuildCall(CallExpression call)
    {
        var name = call.Callee.Name;

        // `new(...)` without a type names no constructor, so there is nothing to create.
        if (name == "new")
        {
            call.AddError("`new` in an expression tree needs a type, as in Type::new(...)");
            return null;
        }

        if (names.ContainsKey(name) || compilation.Scope.TryGet<ScopeItem>(name, out var item)
            && item is VariableScopeItem or ParameterScopeItem)
        {
            return BuildName(call.Callee) is { } target ? BuildInvoke(target, call.Arguments.ToList(), call) : null;
        }

        return CallStatic(compilation.Method.Definition.DeclaringType, call);
    }

    private TreeNode? BuildInvoke(TreeNode target, IReadOnlyList<AstNode> arguments, AstNode at)
    {
        if (target.Type is not TypeDefOrSpec declared || declared.FindMethod("Invoke") is not { } invoke)
        {
            at.AddError($"The type '{target.Type.Name}' cannot be called");
            return null;
        }

        var built = BuildArguments(arguments, invoke, 1, at);
        return built is null
            ? null
            : new TreeNode(Factory("Invoke", "Expression,Expression[]", target.Tree, Trees(built)), invoke.ReturnType);
    }

    private Value Trees(IEnumerable<TreeNode> nodes) => ExpressionArray(nodes.Select(node => node.Tree).ToList());

    private List<TreeNode>? BuildArguments(IReadOnlyList<AstNode> arguments, MethodDesc method, int skip, AstNode at)
    {
        if (arguments.Count != method.ParamSig.Count - skip)
        {
            at.AddError($"'{method.Name}' takes {method.ParamSig.Count - skip} arguments, not {arguments.Count}");
            return null;
        }

        var result = new List<TreeNode>();
        for (var index = 0; index < arguments.Count; index++)
        {
            var type = method.ParamSig[index + skip].Type;
            var node = BuildArgument(arguments[index], type);
            if (node is null)
            {
                return null;
            }

            result.Add(node);
        }

        return result;
    }

    private TreeNode? BuildArgument(AstNode argument, TypeDesc type)
    {
        if (Utils.ValueTreeDelegate(type) is not { } func || argument is LambdaExpression)
        {
            return Build(argument, type) is { } plain ? Coerce(plain, type, argument) : null;
        }

        var result = func.GenericParams[0];
        if (Build(argument, result) is not { } node)
        {
            return null;
        }

        if (node.Type is TypeDefOrSpec { Namespace: "System.Linq.Expressions" })
        {
            return Coerce(node, type, argument);
        }

        if (Coerce(node, result, argument) is not { } body)
        {
            return null;
        }

        var lambda = Factory("Lambda", "Type,Expression,ParameterExpression[]", TypeOfValue(func), body.Tree,
            NewArray(Import(typeof(System.Linq.Expressions.ParameterExpression)), []));
        return new TreeNode(Factory("Quote", "Expression", lambda), type);
    }

    // The overload is chosen while compiling: an exact match of the argument types first, then one they convert to.
    private (MethodDesc Method, List<TreeNode> Arguments)? Resolve(IEnumerable<MethodDesc> methods,
        IReadOnlyList<AstNode> arguments, AstNode at, string name)
    {
        var candidates = methods.Where(method => method.Name == name && Utils.MethodTypeParameters(method).Count == 0
            && method.ParamSig.Count - (method.IsStatic ? 0 : 1) == arguments.Count).ToList();
        if (candidates.Count == 0)
        {
            at.AddError($"No method '{name}' with {arguments.Count} arguments can be used in an expression tree");
            return null;
        }

        if (candidates.Count == 1)
        {
            var only = candidates[0];
            var converted = BuildArguments(arguments, only, only.IsStatic ? 0 : 1, at);
            return converted is null ? null : (only, converted);
        }

        var built = new List<TreeNode>();
        foreach (var argument in arguments)
        {
            if (Build(argument) is not { } node)
            {
                return null;
            }

            built.Add(node);
        }

        bool Matches(MethodDesc method, Func<TypeDesc, TypeDesc, bool> fits) => built
            .Select((node, index) => fits(node.Type, method.ParamSig[index + (method.IsStatic ? 0 : 1)].Type))
            .All(match => match);

        var chosen = candidates.FirstOrDefault(method => Matches(method, SameType))
                     ?? candidates.FirstOrDefault(method => Matches(method, ImplicitTypeCastTable.CanAssignTo));
        if (chosen is null)
        {
            at.AddError($"No overload of '{name}' takes these arguments");
            return null;
        }

        var offset = chosen.IsStatic ? 0 : 1;
        return (chosen, built.Select((node, index) => Coerce(node, chosen.ParamSig[index + offset].Type, at)!).ToList());
    }

    private Value ParameterTypes(MethodDesc method, int skip) => NewArray(Import(typeof(Type)),
        method.ParamSig.Skip(skip).Select(parameter => TypeOfValue(parameter.Type)).ToList());

    private Value Flags() =>
        builder.CreateConvert(ConstInt.CreateI((int)AllMembers), Import(typeof(BindingFlags)), false, false);

    // typeof(Owner).GetMethod(..) or GetConstructor(..), looked up when the tree is built.
    private Value Reflect(TypeDesc owner, string lookup, string signature, params Value[] arguments)
    {
        var method = Utils.InstanceMethods(Import(typeof(Type)))
            .First(candidate => candidate.Name == lookup && candidate.ParamSig.Count == arguments.Length + 1
                && Signature(candidate).EndsWith(signature, StringComparison.Ordinal));
        return builder.Emit(new CallInst(method, [TypeOfValue(owner), .. arguments], true));
    }

    private void Used(MemberDesc member, AstNode at, bool isIndexer = false) =>
        Mappings.ReflectedUses.Add((Mappings.OriginOf(compilation.Method), member, at, isIndexer));

    private Value MethodInfoOf(MethodDesc method) => Reflect(method.DeclaringType, "GetMethod",
        "String,BindingFlags,Type[]", ConstString.Create(method.Name), Flags(),
        ParameterTypes(method, method.IsStatic ? 0 : 1));

    private TreeNode? CallStatic(TypeDesc owner, CallExpression call)
    {
        if (call.TypeArguments.Count > 0)
        {
            return Unsupported(call);
        }

        var resolved = Resolve(Utils.StaticMethods(owner, call), call.Arguments.ToList(), call, call.Callee.Name);
        if (resolved is not var (method, arguments))
        {
            return null;
        }

        Used(method, call);
        return new TreeNode(Factory("Call", "MethodInfo,Expression[]", MethodInfoOf(method), Trees(arguments)),
                method.ReturnType);
    }

    private TreeNode? CallMethod(TreeNode receiver, CallExpression call)
    {
        if (call.TypeArguments.Count > 0)
        {
            return Unsupported(call);
        }

        var methods = Utils.InstanceMethods(Definition(receiver.Type)).Where(method => !method.IsStatic);
        var resolved = Resolve(methods, call.Arguments.ToList(), call, call.Callee.Name);
        if (resolved is not var (method, arguments))
        {
            return null;
        }

        Used(method, call);
        return new TreeNode(Factory("Call", "Expression,MethodInfo,Expression[]", receiver.Tree, MethodInfoOf(method),
                Trees(arguments)), method.ReturnType);
    }

    // A call of a static method that System.Linq.Expressions finds by its name.
    private TreeNode CallByName(TypeDesc owner, string name, IReadOnlyList<TypeDesc> typeArguments,
        IReadOnlyList<TreeNode> arguments, TypeDesc result) =>
        new(Factory("Call", "Type,String,Type[],Expression[]", TypeOfValue(owner), ConstString.Create(name),
            NewArray(Import(typeof(Type)), typeArguments.Select(TypeOfValue).ToList()), Trees(arguments)), result);

    private TreeNode? BuildNew(TypeDesc owner, CallExpression creation)
    {
        var arguments = creation.Arguments.ToList();
        var constructors = owner is TypeDefOrSpec declared
            ? declared.Methods.Where(method => method.Name == ".ctor" && !method.IsStatic).ToList()
            : [];

        if (arguments.Count == 0 && owner.IsValueType && constructors.All(method => method.ParamSig.Count != 1))
        {
            return new TreeNode(Factory("New", "Type", TypeOfValue(owner)), owner);
        }

        if (Resolve(constructors, arguments, creation, ".ctor") is not var (constructor, built))
        {
            return null;
        }

        Used(constructor, creation);
        var info = Reflect(owner, "GetConstructor", "BindingFlags,Type[]", Flags(), ParameterTypes(constructor, 1));
        return new TreeNode(Factory("New", "ConstructorInfo,Expression[]", info, Trees(built)), owner);
    }

    private TreeNode? BuildIndex(TreeNode receiver, IReadOnlyList<AstNode> indices, AstNode at)
    {
        if (receiver.Type is ArrayType && indices.Count == 1)
        {
            var position = Build(indices[0], PrimType.Int32);
            return position is null ? null : ItemAt(receiver, position, at);
        }

        var getters = Utils.InstanceMethods(Definition(receiver.Type)).Where(method => !method.IsStatic);
        if (Resolve(getters, indices, at, "get_Item") is not var (getter, arguments))
        {
            return null;
        }

        Used(getter, at, isIndexer: true);
        return new TreeNode(Factory("Call", "Expression,MethodInfo,Expression[]", receiver.Tree, MethodInfoOf(getter),
            Trees(arguments)), getter.ReturnType);
    }

    // One item of an array or of a type with an integer indexer.
    private TreeNode? ItemAt(TreeNode receiver, TreeNode position, AstNode at)
    {
        if (receiver.Type is ArrayType array)
        {
            return new TreeNode(Factory("ArrayIndex", "Expression,Expression", receiver.Tree, position.Tree),
                array.ElemType);
        }

        if (Utils.InstanceMethods(Definition(receiver.Type)).FirstOrDefault(method => method.Name == "get_Item"
                && method.ParamSig.Count == 2 && SameType(method.ParamSig[1].Type, PrimType.Int32)) is not { } getter)
        {
            at.AddError($"The type '{receiver.Type.Name}' cannot be indexed in an expression tree");
            return null;
        }

        Used(getter, at, isIndexer: true);
        return new TreeNode(Factory("Call", "Expression,MethodInfo,Expression[]", receiver.Tree, MethodInfoOf(getter),
            Trees([position])), getter.ReturnType);
    }
}
