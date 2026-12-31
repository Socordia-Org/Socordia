using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Patterns;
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
                case IsPatternExpression:
                    return "bool";
                case MatchExpression matchExpression:
                    foreach (var arm in matchExpression.Arms)
                    {
                        if (TypeOf(arm.Body, unit, visiting) is { } armType)
                            return armType;
                    }

                    return null;
                case TupleLiteral tuple:
                    return TupleTypeOf(tuple, unit, visiting);
                case Identifier identifier:
                    if (ResolveIdentifier(identifier, unit) is not { } symbol)
                        return null;

                    var declaredType = DeclaredTypeOf(symbol, symbol.Unit, visiting);
                    return FlowTyping.NarrowedType(identifier, symbol.Node, unit,
                        node => ResolveIdentifier(node, unit)?.Node, _resolver) ?? declaredType;
                case CallExpression call:
                    return ResolveIdentifier(call.Callee, unit) is { } function
                        ? DeclaredTypeOf(function, function.Unit, visiting)
                        : null;
                case UnaryOperatorExpression unary:
                    return TypeOf(unary.Operand, unit, visiting);
                case BinaryOperatorExpression binary:
                    return TypeOfBinary(binary, unit, visiting);
                case IndexExpression index:
                    return TypeOfIndex(index, unit, visiting);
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
                    ? LibraryIndex.StaticReturnType(typeName, memberName, _resolver.Assemblies)
                    : DeclaredTypeOf(member, member.Unit, visiting);

            // `receiver.member`: the type of the member on the receiver's type.
            case ".":
                var receiverType = TypeOf(binary.Left, unit, visiting);
                var memberOf = receiverType is null ? null : _resolver.FindTypeDeclaration(unit, receiverType);
                var rightName = AstShapes.MemberNameOf(binary.Right);
                if (rightName is null)
                    return null;

                // `tuple.name` on a named tuple is the element of that name, typed from the tuple's type text.
                if (TupleElementTypeNamed(receiverType, rightName) is { } elementType)
                    return elementType;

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

    private string? TupleTypeOf(TupleLiteral tuple, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        var elementTypes = tuple.Elements.Select(element => TypeOf(element, unit, visiting)).ToList();
        if (elementTypes.Any(type => type is null))
        {
            return null;
        }

        // A named element keeps its name in the type text, so the type reads `(x: i32, y: i32)`.
        var parts = elementTypes.Select((type, index) =>
            index < tuple.ElementNames.Count && tuple.ElementNames[index] is { } name ? $"{name}: {type}" : type);
        return $"({string.Join(", ", parts)})";
    }

    private string? DeclaredTypeOfIdentifier(Identifier identifier, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        if (PatternScopes.DeclaringPatternOf(identifier) is { } declaringPattern)
            return PatternBindingType(identifier, declaringPattern, unit, visiting);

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

    private string? PatternBindingType(Identifier target, Pattern declaringPattern, CompilationUnit unit,
        HashSet<AstNode> visiting)
    {
        var root = PatternScopes.RootPatternOf(declaringPattern);
        var subject = PatternScopes.SubjectOf(root);
        var subjectType = subject is null ? null : TypeOf(subject, unit, visiting);
        return PatternBindingType(target, root, subjectType, unit, visiting);
    }

    private string? PatternBindingType(Identifier target, Pattern pattern, string? subjectType, CompilationUnit unit,
        HashSet<AstNode> visiting)
    {
        switch (pattern)
        {
            case TypePattern typePattern when typePattern.Binding is { } binding && ReferenceEquals(binding, target):
                return AstShapes.TypeDisplay(typePattern.Type) ?? subjectType;
            case BindingPattern bindingPattern when ReferenceEquals(bindingPattern.Name, target):
                return subjectType;
            case TuplePattern tuplePattern:
                var elementTypes = SplitTupleTypes(subjectType);
                for (var i = 0; i < tuplePattern.Elements.Count; i++)
                {
                    if (ContainsBinding(tuplePattern.Elements[i], target))
                    {
                        return PatternBindingType(target, tuplePattern.Elements[i],
                            i < elementTypes.Count ? elementTypes[i] : null, unit, visiting);
                    }
                }

                return null;
            case PositionalPattern positionalPattern:
                foreach (var element in positionalPattern.Elements)
                {
                    if (ContainsBinding(element, target))
                        return PatternBindingType(target, element, null, unit, visiting);
                }

                return null;
            case PropertyPattern propertyPattern:
                var effectiveType = propertyPattern.HasType
                    ? AstShapes.TypeDisplay(propertyPattern.Type)
                    : subjectType;
                foreach (var subpattern in propertyPattern.Subpatterns)
                {
                    if (!ContainsBinding(subpattern.Pattern, target))
                        continue;

                    var memberType = effectiveType is null
                        ? null
                        : MemberValueType(unit, effectiveType, subpattern.Name.Name);
                    return PatternBindingType(target, subpattern.Pattern, memberType, unit, visiting);
                }

                return null;
            case PropertySubpattern subpattern:
                return PatternBindingType(target, subpattern.Pattern, subjectType, unit, visiting);
            default:
                return null;
        }
    }

    private static bool ContainsBinding(Pattern pattern, Identifier target) =>
        PatternScopes.Bindings(pattern).Any(binding => ReferenceEquals(binding, target));

    private static List<string> SplitTupleTypes(string? type)
    {
        if (type is null)
            return [];

        var trimmed = type.Trim();
        if (trimmed.StartsWith("(", StringComparison.Ordinal) && trimmed.EndsWith(")", StringComparison.Ordinal))
            trimmed = trimmed[1..^1];

        if (trimmed.Length == 0)
            return [];

        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < trimmed.Length; i++)
        {
            switch (trimmed[i])
            {
                case '(' or '[' or '{' or '<':
                    depth++;
                    break;
                case ')' or ']' or '}' or '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(trimmed[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        parts.Add(trimmed[start..].Trim());

        // A part `name: type` names its element; the element's type is what follows the name.
        return parts.Select(part => StripElementName(part)).ToList();
    }

    // The type of an element written `name: type`, or the part itself when the element has no name.
    private static string StripElementName(string part)
    {
        var colon = part.IndexOf(':');
        return colon > 0 && part[..colon].Trim() is { Length: > 0 } name && name.All(c => char.IsLetterOrDigit(c) || c == '_')
            ? part[(colon + 1)..].Trim()
            : part;
    }

    // The named elements of a tuple type text such as `(x: i32, y: i32)`, in order. A tuple without names gives none.
    public static IReadOnlyList<(string Name, string Type)> NamedTupleElements(string? type)
    {
        if (type is null)
        {
            return [];
        }

        var trimmed = type.Trim();
        if (!trimmed.StartsWith("(", StringComparison.Ordinal) || !trimmed.EndsWith(")", StringComparison.Ordinal))
        {
            return [];
        }

        var rawParts = SplitRawTupleParts(trimmed[1..^1]);
        var types = SplitTupleTypes(type);
        var named = new List<(string Name, string Type)>();
        for (var i = 0; i < rawParts.Count && i < types.Count; i++)
        {
            var colon = rawParts[i].IndexOf(':');
            if (colon > 0 && rawParts[i][..colon].Trim() is { Length: > 0 } name
                && name.All(c => char.IsLetterOrDigit(c) || c == '_'))
            {
                named.Add((name, types[i]));
            }
        }

        return named;
    }

    // The type of the element `name` in a tuple type text such as `(x: i32, y: i32)`, or null when there is none.
    // `text[i]` is a `char` for a string and the element type for an array. The index itself does not change the type.
    private string? TypeOfIndex(IndexExpression index, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        var receiverType = TypeOf(index.Array, unit, visiting);
        if (receiverType is null)
            return null;

        if (receiverType.Trim() is "string" or "System.String")
            return "char";

        return receiverType.Trim().EndsWith("[]", StringComparison.Ordinal) ? AstShapes.ElementType(receiverType) : null;
    }

    private static string? TupleElementTypeNamed(string? type, string name)
    {
        if (type is null)
        {
            return null;
        }

        var trimmed = type.Trim();
        if (!trimmed.StartsWith("(", StringComparison.Ordinal) || !trimmed.EndsWith(")", StringComparison.Ordinal))
        {
            return null;
        }

        var parts = SplitTupleTypes(type);
        var rawParts = SplitRawTupleParts(trimmed[1..^1]);
        for (var i = 0; i < rawParts.Count; i++)
        {
            var colon = rawParts[i].IndexOf(':');
            if (colon > 0 && rawParts[i][..colon].Trim() == name)
            {
                return i < parts.Count ? parts[i] : null;
            }
        }

        return null;
    }

    // The parts of a tuple type text, without splitting inside nested brackets, keeping each part's name.
    private static List<string> SplitRawTupleParts(string inner)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < inner.Length; i++)
        {
            switch (inner[i])
            {
                case '(' or '[' or '{' or '<':
                    depth++;
                    break;
                case ')' or ']' or '}' or '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(inner[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        parts.Add(inner[start..].Trim());
        return parts;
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
        if ((!text.StartsWith("Func<", StringComparison.Ordinal)
            && !text.StartsWith("Action<", StringComparison.Ordinal)
            && !text.StartsWith("System.Func<", StringComparison.Ordinal)
            && !text.StartsWith("System.Action<", StringComparison.Ordinal))
            || !NameText.TryGetTypeArguments(text, out var arguments))
            return [];

        return text.Contains("Action<", StringComparison.Ordinal)
            ? arguments
            : arguments.Take(Math.Max(0, arguments.Count - 1)).ToList();
    }

    // The type the receiver of a member access is declared with, from the innermost binding: parameter, local, then
    // field. A binding without a declared type takes the type its initializer produces. `matchings` are the nodes the
    // caret stands in, innermost last.
    public string? ReceiverTypeText(CompilationUnit unit, string receiver, IReadOnlyList<AstNode> matchings, int offset) =>
        ReceiverType(unit, receiver.Trim(), matchings, offset, new HashSet<string>(StringComparer.Ordinal));

    private string? ReceiverType(CompilationUnit unit, string receiver, IReadOnlyList<AstNode> matchings, int offset,
        HashSet<string> seen)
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

        if (NameText.IsSimpleIdentifier(receiver))
        {
            if (!seen.Add(receiver))
                return null;

            var cursorNode = ScopeBuilder.Innermost(unit.Declarations, offset);
            if (PatternScopes.VisibleBindingAt(cursorNode, receiver) is { } patternBinding
                && PatternScopes.DeclaringPatternOf(patternBinding) is { } declaringPattern)
                return PatternBindingType(patternBinding, declaringPattern, unit, new HashSet<AstNode>());

            if (cursorNode is not null
                && FlowTyping.NarrowedReceiverType(cursorNode, receiver, unit,
                    node => ResolveIdentifier(node, unit)?.Node, _resolver) is { } narrowedReceiver)
                return narrowedReceiver;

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
                                   ?? ReceiverExpressionType(unit, local.Initializer, matchings, offset, seen);
                        break;

                    case ClassDeclaration type:
                        var field = type.Children.OfType<VariableStatement>().FirstOrDefault(v => v.Name == receiver);
                        if (field is not null)
                            return AstShapes.SimpleName(field.Type)
                                   ?? ReceiverExpressionType(unit, field.Initializer, matchings, offset, seen);
                        break;
                }
            }

            return null;
        }

        // A receiver that is not a plain name is an expression, such as `Point::new(1, 2)` or `items[0]`. The text is
        // parsed with the regular expression parser, so every call and chain resolves the same way as in source.
        var expression = ParseReceiverExpression(receiver);
        return expression is null ? null : ReceiverExpressionType(unit, expression, matchings, offset, seen);
    }

    // The type a receiver expression produces. A binding without a type annotation gets the type of its initializer,
    // and a receiver expression gets the type of the constructor, function or member it ends with.
    private string? ReceiverExpressionType(CompilationUnit unit, AstNode? node, IReadOnlyList<AstNode> matchings,
        int offset, HashSet<string> seen) => node switch
    {
        BinaryOperatorExpression { Operator: "::" } binary => ReceiverStaticMemberType(unit, binary),
        BinaryOperatorExpression { Operator: "." } binary => ReceiverMemberType(
            unit, ReceiverExpressionType(unit, binary.Left, matchings, offset, seen), binary.Right),
        CallExpression call => ReturnTypeOf(call.Callee.Name),
        CastExpression cast => AstShapes.SimpleName(cast.Type),
        Identifier identifier => ReceiverType(unit, identifier.Name, matchings, offset, seen),
        LiteralNode literal => AstShapes.PrimitiveTypeOf(literal.Value),
        _ => null
    };

    private string? ReceiverStaticMemberType(CompilationUnit unit, BinaryOperatorExpression binary)
    {
        var typeName = AstShapes.DottedTypeNameText(binary.Left);
        if (typeName is null)
            return null;

        typeName = AstShapes.WithoutTypeArguments(typeName);

        return binary.Right switch
        {
            // `Type::new(...)` produces an instance of the type, which is the type itself.
            CallExpression call when call.Callee.Name == "new" => typeName,
            CallExpression call => StaticReturnTypeOf(unit, typeName, call.Callee.Name),
            Identifier member => MemberValueType(unit, typeName, member.Name),
            _ => null
        };
    }

    private string? ReceiverMemberType(CompilationUnit unit, string? receiverType, AstNode member)
    {
        if (receiverType is null)
            return null;

        return member switch
        {
            CallExpression call => MemberReturnTypeOf(unit, receiverType, call.Callee.Name),
            Identifier identifier => MemberValueType(unit, receiverType, identifier.Name),
            _ => null
        };
    }

    private string? StaticReturnTypeOf(CompilationUnit unit, string typeName, string name)
    {
        var type = _resolver.FindTypeDeclaration(unit, typeName);
        if (type?.Node is Declaration declaration)
        {
            return TypeMembers.FunctionsOf(declaration, _units, typeName)
                .Where(function => function.HasModifier(Modifier.Static) || declaration.HasModifier(Modifier.Static))
                .Where(function => function.Signature.Name.Name == name)
                .Select(function => AstShapes.SimpleName(function.Signature.ReturnType))
                .FirstOrDefault(result => result is not null);
        }

        return LibraryIndex.StaticReturnType(typeName, name, _resolver.Assemblies);
    }

    private string? MemberReturnTypeOf(CompilationUnit unit, string typeName, string name)
    {
        var type = _resolver.FindTypeDeclaration(unit, typeName);
        if (type?.Node is Declaration declaration)
        {
            return TypeMembers.FunctionsOf(declaration, _units, typeName)
                .Where(function => function is not ConstructorDefinition and not DestructorDefinition
                    and not FinalizerDefinition)
                .Where(function => function.Signature.Name.Name == name)
                .Select(function => AstShapes.SimpleName(function.Signature.ReturnType))
                .FirstOrDefault(result => result is not null);
        }

        return LibraryIndex.MethodReturnType(typeName, name, isStatic: false, _resolver.Assemblies);
    }

    private string? MemberValueType(CompilationUnit unit, string typeName, string name)
    {
        var type = _resolver.FindTypeDeclaration(unit, typeName);
        if (type?.Node is Declaration declaration)
        {
            var field = declaration.Children.OfType<VariableStatement>().FirstOrDefault(candidate => candidate.Name == name);
            if (field is not null)
                return AstShapes.SimpleName(field.Type);

            var property = TypeMembers.PropertiesOf(declaration, _units, typeName)
                .FirstOrDefault(candidate => candidate.Name == name);
            return property is null ? null : AstShapes.SimpleName(property.Type);
        }

        return LibraryIndex.ValueType(typeName, name, _resolver.Assemblies);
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
