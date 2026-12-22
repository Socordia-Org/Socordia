using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.LSP.Core;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Binding;

// Binds names and expressions of a snapshot to declarations and to the type they produce. The type is carried as it is
// written in the source - the display text - which keeps resolution of incomplete code predictable.
internal sealed class ExpressionBinder
{
    private readonly IReadOnlyList<CompilationUnit> _units;
    private readonly TypeResolver _resolver;

    public ExpressionBinder(IReadOnlyList<CompilationUnit> units, TypeResolver resolver)
    {
        _units = units;
        _resolver = resolver;
    }

    public IReadOnlyList<CompilationUnit> Units => _units;

    // The declaration a name refers to at the cursor: local bindings and top-level declarations win, member access on
    // a receiver or a type is resolved through the type of the receiver, and declarations of other documents match by
    // their top-level name.
    public BoundNode? Resolve(CompilationUnit unit, AstNode? cursorNode, string name)
    {
        // The name in a function's signature is the declaration itself, so hovering it describes that overload
        // rather than the first declaration with the same name.
        if (cursorNode is Identifier declarationName
            && declarationName.Parent is Signature declarationSignature
            && ReferenceEquals(declarationSignature.Name, declarationName)
            && declarationSignature.Parent is FunctionDefinition declaration)
            return new BoundNode(unit, declaration, name);

        if (TryResolveMember(unit, cursorNode, name) is { } member)
            return member;

        var node = ScopeBuilder.Resolve(unit.Declarations, cursorNode, name);
        if (node is not null)
            return new BoundNode(unit, node, name);

        foreach (var candidate in _units)
        {
            foreach (var candidateDeclaration in candidate.Declarations.Children.OfType<Declaration>())
            {
                if (DeclarationNames.Of(candidateDeclaration) == name)
                    return new BoundNode(candidate, candidateDeclaration, name);
            }
        }

        return null;
    }

    // The type an expression evaluates to, as it is written in the source.
    public string? TypeOf(AstNode node, CompilationUnit unit) =>
        TypeOf(node, unit, new HashSet<AstNode>(ReferenceEqualityComparer.Instance));

    // The type a resolved declaration introduces: its declared type, or the type its initializer produces.
    public string? DeclaredTypeOf(BoundNode symbol) =>
        DeclaredTypeOf(symbol, symbol.Unit, new HashSet<AstNode>(ReferenceEqualityComparer.Instance));

    public BoundNode? ResolveIdentifier(Identifier identifier, CompilationUnit unit)
    {
        var cursor = AstShapes.CursorOf(identifier);
        if (TryResolveMember(unit, cursor, identifier.Name) is { } member)
            return member;

        var node = ScopeBuilder.Resolve(unit.Declarations, cursor, identifier.Name);
        if (node is not null)
            return new BoundNode(unit, node, identifier.Name);

        foreach (var candidate in _units)
        {
            foreach (var declaration in candidate.Declarations.Children.OfType<Declaration>())
            {
                if (DeclarationNames.Of(declaration) == identifier.Name)
                    return new BoundNode(candidate, declaration, identifier.Name);
            }
        }

        return null;
    }

    private BoundNode? TryResolveMember(CompilationUnit unit, AstNode? cursorNode, string name)
    {
        // The innermost node on `receiver.Method()` can be the call itself or, since every node carries its position,
        // the name of the member. The receiver is what the access on top of them gives.
        if (cursorNode is Identifier memberName)
        {
            cursorNode = memberName.Parent switch
            {
                CallExpression enclosing when ReferenceEquals(enclosing.Callee, memberName) => enclosing,
                BinaryOperatorExpression owner when ReferenceEquals(owner.Right, memberName) => owner,
                _ => cursorNode
            };
        }

        // The innermost node on a member call such as `receiver.Method()` is the call itself, so the access that
        // gives the receiver is its parent. Arguments are left to ordinary scope resolution.
        if (cursorNode is CallExpression call
            && call.Callee.Name == name
            && call.Parent is BinaryOperatorExpression access
            && access.Operator is "." or "::"
            && ReferenceEquals(access.Right, call))
            cursorNode = access;

        if (cursorNode is not BinaryOperatorExpression binary)
            return null;

        if (binary.Operator is not ("." or "::"))
            return null;

        if (AstShapes.MemberNameOf(binary.Right) != name)
            return null;

        var typeName = binary.Operator == "::"
            ? AstShapes.TypeNameText(binary.Left)
            : TypeOf(binary.Left, unit);

        if (typeName is null)
            return null;

        var type = _resolver.FindTypeDeclaration(unit, typeName);
        if (type is null)
            return null;

        // `Type::new(...)` creates an instance, and the constructor is generated rather than written in source.
        if (name == "new")
            return new BoundNode(type.Unit, type.Node, name);

        return FindMember(type, name);
    }

    public BoundNode? FindMember(BoundNode type, string name) =>
        FindMemberIn(type, name, new HashSet<AstNode>(ReferenceEqualityComparer.Instance))
        ?? FindImplementedMember(type, name);

    private BoundNode? FindMemberIn(BoundNode type, string name, HashSet<AstNode> visited)
    {
        if (!visited.Add(type.Node))
            return null;

        // Only the members declared directly on the type count; a parameter of one of its methods must not shadow a
        // field with the same name. A bitfield keeps its members in a block, so those are read from the declaration.
        IEnumerable<AstNode> members = type.Node is BitFieldDeclaration bitField ? bitField.Members : type.Node.Children;

        foreach (var declaration in members.OfType<Declaration>())
        {
            if (DeclarationNames.Of(declaration) == name)
                return new BoundNode(type.Unit, declaration, name);
        }

        if (type.Node is ClassDeclaration { BaseType: { } baseType }
            && _resolver.FindTypeDeclaration(type.Unit, baseType.ToString()) is { } baseTypeSymbol)
            return FindMemberIn(baseTypeSymbol, name, visited);

        return null;
    }

    private BoundNode? FindImplementedMember(BoundNode type, string name)
    {
        if (type.Node is not Declaration declaration)
            return null;

        var typeName = DeclarationNames.Of(declaration);
        if (typeName is null)
            return null;

        foreach (var unit in _units)
        {
            foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>())
            {
                if (TypeNameSyntax.LastSegment(implementation.Target.ToString()) != typeName)
                    continue;

                foreach (var member in implementation.Members.OfType<Declaration>())
                {
                    if (DeclarationNames.Of(member) == name)
                        return new BoundNode(unit, member, name);
                }
            }
        }

        return null;
    }

    private string? TypeOf(AstNode node, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        if (!visiting.Add(node))
            return null;

        try
        {
            switch (node)
            {
                case LiteralNode literal:
                    return AstShapes.PrimitiveTypeOf(literal.Value);
                case InterpolatedStringExpression:
                    return "string";
                case NoneLiteral:
                    return "none";
                case DefaultLiteral { Type: { } defaultType }:
                    return AstShapes.TypeDisplay(defaultType);
                case UnitLiteral unitLiteral:
                    return "unit " + unitLiteral.Unit;
                case CastExpression cast:
                    return AstShapes.TypeDisplay(cast.Type);
                case Identifier identifier:
                    return ResolveIdentifier(identifier, unit) is { } symbol
                        ? DeclaredTypeOf(symbol, symbol.Unit, visiting)
                        : null;
                case CallExpression call:
                    return ResolveIdentifier(call.Callee, unit) is { } function
                        ? DeclaredTypeOf(function, function.Unit, visiting)
                        : null;
                case UnaryOperatorExpression unary:
                    return TypeOf(unary.Operand, unit, visiting);
                case BinaryOperatorExpression binary:
                    return TypeOfBinary(binary, unit, visiting);
                default:
                    return null;
            }
        }
        finally
        {
            visiting.Remove(node);
        }
    }

    private string? TypeOfBinary(BinaryOperatorExpression binary, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        switch (binary.Operator)
        {
            // `Type::new(...)` and static member access.
            case "::":
                var typeName = AstShapes.TypeNameText(binary.Left);
                if (typeName is null)
                    return null;

                var memberName = AstShapes.MemberNameOf(binary.Right);
                if (memberName is null or "new")
                    return typeName;

                // A function of a type that is not declared here, such as `System.Console::ReadLine()`, comes from the
                // libraries. The type on the left is the receiver, not the result, so it is never shown as one.
                var type = _resolver.FindTypeDeclaration(unit, typeName);
                var member = type is null ? null : FindMember(type, memberName);
                return member is null
                    ? LibraryIndex.StaticReturnType(typeName, memberName)
                    : DeclaredTypeOf(member, member.Unit, visiting);

            // `receiver.member`: the type of the member on the receiver's type.
            case ".":
                var receiverType = TypeOf(binary.Left, unit, visiting);
                var memberOf = receiverType is null ? null : _resolver.FindTypeDeclaration(unit, receiverType);
                var rightName = AstShapes.MemberNameOf(binary.Right);
                if (rightName is null)
                    return null;

                // `WithCancellation` is an extension on an async sequence that keeps its element type, so a loop over
                // the result still knows the loop variable's type.
                if (rightName == "WithCancellation" && receiverType is not null)
                    return receiverType;

                if (memberOf is null)
                    return null;

                var right = FindMember(memberOf, rightName);
                return right is null ? null : DeclaredTypeOf(right, right.Unit, visiting);

            default:
                return TypeOf(binary.Left, unit, visiting) ?? TypeOf(binary.Right, unit, visiting);
        }
    }

    private string? DeclaredTypeOf(BoundNode symbol, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        switch (symbol.Node)
        {
            case VariableStatement variable:
                return AstShapes.TypeDisplay(variable.Type) ?? TypeOf(variable.Initializer, unit, visiting);
            case ParameterDeclaration parameter:
                return AstShapes.TypeDisplay(parameter.Type) ?? LambdaParameterType(parameter, unit);
            case FunctionDefinition function:
                return AstShapes.TypeDisplay(function.Signature.ReturnType);
            case EnumMemberDeclaration member:
                return member.Parent is EnumDeclaration ownerEnum ? ownerEnum.Name : null;
            case Identifier identifier:
                return DeclaredTypeOfIdentifier(identifier, unit, visiting);
            case TypeAliasDeclaration alias:
                return alias.Type is TypeName aliasType
                    ? AstShapes.TypeDisplay(aliasType)
                    : alias.Type.ToString();
            case MixinDeclaration mixin:
                return mixin.Name;
            case ClassDeclaration type:
                return type.Name;
            case EnumDeclaration enumDeclaration:
                return enumDeclaration.Name;
            case UnionDeclaration unionDeclaration:
                return unionDeclaration.Name;
            case BitFieldDeclaration bitField:
                return bitField.Name;
            case UnitDeclaration unitDeclaration:
                return unitDeclaration.Name;
            case UnitGroupDeclaration group:
                return group.Name;
            default:
                return null;
        }
    }

    private string? DeclaredTypeOfIdentifier(Identifier identifier, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        switch (identifier.Parent)
        {
            case ForStatement loop when ReferenceEquals(loop.VarExpr, identifier):
                return AstShapes.TypeDisplay(loop.Type as TypeName)
                       ?? AstShapes.ElementType(TypeOf(loop.Arr, unit, visiting));
            case CatchStatement catchStatement when ReferenceEquals(catchStatement.ExceptionValueName, identifier):
                return catchStatement.ExceptionType.Name;
            default:
                return null;
        }
    }

    // A lambda parameter written without a type takes the type its position has in the delegate the lambda is bound to:
    // `let add: Func<i32, i32, i32> = (a, b) => a + b;` gives `a` the type i32.
    public string? LambdaParameterType(ParameterDeclaration parameter, CompilationUnit unit)
    {
        if (parameter.Parent is not LambdaExpression lambda)
            return null;

        var position = lambda.Parameters.ToList().FindIndex(candidate => ReferenceEquals(candidate, parameter));
        if (position < 0)
            return null;

        switch (lambda.Parent)
        {
            case VariableStatement { Type: var declared }:
                var arguments = DelegateArguments(declared?.ToString() ?? string.Empty);
                return position < arguments.Count ? arguments[position] : null;

            case CallExpression call when ResolveIdentifier(call.Callee, unit) is { Node: FunctionDefinition function }:
                var index = call.Arguments.ToList().FindIndex(argument => ReferenceEquals(argument, lambda));
                var parameters = function.Signature.Parameters.ToList();
                if (index < 0 || index >= parameters.Count)
                    return null;

                var parameterDelegate = DelegateArguments(AstShapes.TypeDisplay(parameters[index].Type) ?? string.Empty);
                return position < parameterDelegate.Count ? parameterDelegate[position] : null;

            default:
                return null;
        }
    }

    // The type arguments of a `Func<…>` or `Action<…>` written as text, split at the commas that are not nested in
    // brackets. A `Func`'s last argument is the result, so only the leading ones are parameter types.
    private static List<string> DelegateArguments(string text)
    {
        var open = text.IndexOf('<');
        if (open < 0 || !text.EndsWith('>') || (!text.StartsWith("Func<", StringComparison.Ordinal)
            && !text.StartsWith("Action<", StringComparison.Ordinal)
            && !text.StartsWith("System.Func<", StringComparison.Ordinal)
            && !text.StartsWith("System.Action<", StringComparison.Ordinal)))
            return [];

        var inner = text[(open + 1)..^1];
        var arguments = new List<string>();
        var depth = 0;
        var start = 0;
        for (var index = 0; index < inner.Length; index++)
        {
            if (inner[index] == '<')
                depth++;
            else if (inner[index] == '>')
                depth--;
            else if (inner[index] == ',' && depth == 0)
            {
                arguments.Add(inner[start..index].Trim());
                start = index + 1;
            }
        }

        arguments.Add(inner[start..].Trim());

        return text.Contains("Action<", StringComparison.Ordinal)
            ? arguments
            : arguments.Take(Math.Max(0, arguments.Count - 1)).ToList();
    }

    // The type the receiver of a member access is declared with, from the innermost binding: parameter, local, then
    // field. A binding without a declared type takes the type its initializer produces. `matchings` are the nodes the
    // caret stands in, innermost last.
    public string? ReceiverTypeText(string receiver, IReadOnlyList<AstNode> matchings, int offset) =>
        ReceiverType(receiver.Trim(), matchings, offset, new HashSet<string>(StringComparer.Ordinal));

    private string? ReceiverType(string receiver, IReadOnlyList<AstNode> matchings, int offset, HashSet<string> seen)
    {
        // `self.` completes the members of the type the caret stands in.
        if (receiver == "self")
        {
            for (var i = matchings.Count - 1; i >= 0; i--)
            {
                if (matchings[i] is ClassDeclaration type)
                    return type.Name;

                // Inside an implement block `self` is the type the block implements.
                if (matchings[i] is ImplementationDeclaration implementation)
                    return TypeNameSyntax.LastSegment(implementation.Target.ToString());
            }

            return null;
        }

        if (AstShapes.IsSimpleIdentifier(receiver))
        {
            if (!seen.Add(receiver))
                return null;

            for (var i = matchings.Count - 1; i >= 0; i--)
            {
                switch (matchings[i])
                {
                    case FunctionDefinition function:
                        var parameter = function.Signature.Parameters.FirstOrDefault(candidate => candidate.Name == receiver);
                        if (parameter is not null)
                            return AstShapes.SimpleName(parameter.Type);

                        // Blocks carry no span, so locals are searched in the enclosing function's body.
                        var local = LocalOf(function, receiver, offset);
                        if (local is not null)
                            return AstShapes.SimpleName(local.Type)
                                   ?? ReceiverExpressionType(local.Initializer, matchings, offset, seen);
                        break;

                    case ClassDeclaration type:
                        var field = type.Children.OfType<VariableStatement>().FirstOrDefault(v => v.Name == receiver);
                        if (field is not null)
                            return AstShapes.SimpleName(field.Type)
                                   ?? ReceiverExpressionType(field.Initializer, matchings, offset, seen);
                        break;
                }
            }

            return null;
        }

        // A receiver that is not a plain name is an expression, such as `Point::new(1, 2)` or `items[0]`. The text is
        // parsed with the regular expression parser, so every call and chain resolves the same way as in source.
        var expression = ParseReceiverExpression(receiver);
        return expression is null ? null : ReceiverExpressionType(expression, matchings, offset, seen);
    }

    // The type a receiver expression produces. A binding without a type annotation gets the type of its initializer,
    // and a receiver expression gets the type of the constructor, function or member it ends with.
    private string? ReceiverExpressionType(AstNode? node, IReadOnlyList<AstNode> matchings, int offset,
        HashSet<string> seen) => node switch
    {
        BinaryOperatorExpression { Operator: "::" } binary => ReceiverStaticMemberType(binary, matchings, offset, seen),
        BinaryOperatorExpression { Operator: "." } binary => ReceiverMemberType(
            ReceiverExpressionType(binary.Left, matchings, offset, seen), binary.Right),
        CallExpression call => ReturnTypeOf(call.Callee.Name),
        CastExpression cast => AstShapes.SimpleName(cast.Type),
        Identifier identifier => ReceiverType(identifier.Name, matchings, offset, seen),
        LiteralNode literal => AstShapes.PrimitiveTypeOf(literal.Value),
        _ => null
    };

    private string? ReceiverStaticMemberType(BinaryOperatorExpression binary, IReadOnlyList<AstNode> matchings,
        int offset, HashSet<string> seen)
    {
        var typeName = AstShapes.DottedTypeNameText(binary.Left);
        if (typeName is null)
            return null;

        typeName = AstShapes.WithoutTypeArguments(typeName);

        return binary.Right switch
        {
            // `Type::new(...)` produces an instance of the type, which is the type itself.
            CallExpression call when call.Callee.Name == "new" => typeName,
            CallExpression call => StaticReturnTypeOf(typeName, call.Callee.Name),
            Identifier member => MemberValueType(typeName, member.Name),
            _ => null
        };
    }

    private string? ReceiverMemberType(string? receiverType, AstNode member)
    {
        if (receiverType is null)
            return null;

        return member switch
        {
            CallExpression call => MemberReturnTypeOf(receiverType, call.Callee.Name),
            Identifier identifier => MemberValueType(receiverType, identifier.Name),
            _ => null
        };
    }

    private string? StaticReturnTypeOf(string typeName, string name)
    {
        var type = _resolver.FindTypeInDocuments(typeName);
        if (type?.Node is Declaration declaration)
        {
            return TypeMembers.FunctionsOf(declaration, _units, typeName)
                .Where(function => function.HasModifier(Modifier.Static) || declaration.HasModifier(Modifier.Static))
                .Where(function => function.Signature.Name.Name == name)
                .Select(function => AstShapes.SimpleName(function.Signature.ReturnType))
                .FirstOrDefault(result => result is not null);
        }

        return LibraryIndex.StaticReturnType(typeName, name);
    }

    private string? MemberReturnTypeOf(string typeName, string name)
    {
        var type = _resolver.FindTypeInDocuments(typeName);
        if (type?.Node is Declaration declaration)
        {
            return TypeMembers.FunctionsOf(declaration, _units, typeName)
                .Where(function => function is not ConstructorDefinition and not DestructorDefinition
                    and not FinalizerDefinition)
                .Where(function => function.Signature.Name.Name == name)
                .Select(function => AstShapes.SimpleName(function.Signature.ReturnType))
                .FirstOrDefault(result => result is not null);
        }

        return LibraryIndex.MethodReturnType(typeName, name, isStatic: false);
    }

    private string? MemberValueType(string typeName, string name)
    {
        var type = _resolver.FindTypeInDocuments(typeName);
        if (type?.Node is Declaration declaration)
        {
            var field = declaration.Children.OfType<VariableStatement>().FirstOrDefault(candidate => candidate.Name == name);
            if (field is not null)
                return AstShapes.SimpleName(field.Type);

            var property = TypeMembers.PropertiesOf(declaration, _units, typeName)
                .FirstOrDefault(candidate => candidate.Name == name);
            return property is null ? null : AstShapes.SimpleName(property.Type);
        }

        return LibraryIndex.ValueType(typeName, name);
    }

    private string? ReturnTypeOf(string name)
    {
        var function = _units
            .SelectMany(unit => unit.Declarations.Children.OfType<FunctionDefinition>())
            .FirstOrDefault(candidate => candidate.Signature.Name.Name == name);

        return function is null ? null : AstShapes.SimpleName(function.Signature.ReturnType);
    }

    private static AstNode? ParseReceiverExpression(string text)
    {
        var unit = CompilationUnit.FromText("receiver.scs", $"func __receiver() -> none {{ let __receiver = {text}; }}");

        if (unit.Messages.Count > 0)
            return null;

        var function = unit.Declarations.Children.OfType<FunctionDefinition>().FirstOrDefault();
        var local = function?.Body?.Children.OfType<VariableStatement>().FirstOrDefault();
        return local?.Initializer;
    }

    // The last local with that name that is declared before the offset, so a later shadowing does not apply.
    private static VariableStatement? LocalOf(FunctionDefinition function, string receiver, int offset) =>
        DeclaredLocals((AstNode?)function.Body ?? function)
            .Where(local => local.Name == receiver && (local.Span is not { } span || span.Start <= offset))
            .LastOrDefault();

    private static IEnumerable<VariableStatement> DeclaredLocals(AstNode node)
    {
        foreach (var child in node.Children)
        {
            if (child is null)
                continue;

            if (child is VariableStatement local)
                yield return local;

            foreach (var nested in DeclaredLocals(child))
                yield return nested;
        }
    }
}
