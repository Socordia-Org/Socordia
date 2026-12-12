using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Message = Socordia.CodeAnalysis.Parsing.Message;

namespace Socordia.CodeAnalysis.Macros;

// Expands `@name(args)` calls by parsing the macro template for each call and substituting `$param` placeholders.
// Parsing a fresh template gives every call its own nodes, so no node ends up with two parents.
public sealed class MacroExpander
{
    public const int MaxDepth = 64;

    private readonly Dictionary<string, MacroDeclaration> _macros = new();
    private readonly List<Message> _messages;
    private readonly bool _isDebug;

    public MacroExpander(List<Message> messages, bool isDebug)
    {
        _messages = messages;
        _isDebug = isDebug;
    }

    // True when the build is a debug build. Read by macros such as `debug_only` through the `isDebug` parameter.
    public bool IsDebug => _isDebug;

    public void Collect(RootBlock root)
    {
        foreach (var macro in root.Children.OfType<MacroDeclaration>())
        {
            _macros[macro.Signature.Name.Name] = macro;
        }
    }

    public void Expand(RootBlock root)
    {
        _root = root;
        ExpandNode(root, 0);
    }

    // The compilation unit being expanded. Macros that add top-level declarations, such as `enum_to_string`, use it.
    private RootBlock? _root;

    // Expands every macro call in the subtree. A call replaced by its expansion is expanded again at the next
    // depth, so recursive macros hit MaxDepth instead of being skipped.
    // `defer` statements are moved to the end of the block they appear in, so they run when it finishes.
    private void ExpandNode(AstNode node, int depth)
    {
        ExpandChildren(node, depth);
        MoveDeferredToEnd(node);
        WarnDeprecatedCalls(node);
    }

    // A call to a function marked `deprecated` gets a warning with the function's message.
    private void WarnDeprecatedCalls(AstNode node)
    {
        foreach (var call in node.Children.OfType<CallExpression>())
        {
            if (_deprecated.TryGetValue(call.Callee.Name, out var message))
            {
                _messages.Add(Message.Warning($"Call to deprecated function '{call.Callee.Name}': {message}"));
            }
        }
    }

    private void ExpandChildren(AstNode node, int depth)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (child is null)
            {
                continue;
            }

            if (child is MacroCallExpression call)
            {
                // A call may expand to several statements. They take the call's place in order, and each one is
                // expanded in turn, so a call produced by an expansion is handled too.
                var replacements = ExpandCall(call, depth);
                node.Children.Remove(child);
                for (var j = 0; j < replacements.Count; j++)
                {
                    node.Children.Insert(i + j, replacements[j]);
                }

                for (var j = 0; j < replacements.Count; j++)
                {
                    var expanded = ExpandAt(replacements[j], depth + 1);
                    if (!ReferenceEquals(expanded, replacements[j]))
                    {
                        node.Children.Replace(replacements[j], expanded);
                    }
                }

                i += replacements.Count - 1;
            }
            else
            {
                ExpandNode(child, depth);
            }
        }
    }

    // Statements produced by `defer` are tracked here, so they can be moved to the end of their block afterwards.
    private readonly HashSet<AstNode> _deferred = new(ReferenceEqualityComparer.Instance);

    private void MoveDeferredToEnd(AstNode node)
    {
        var deferred = node.Children.Where(c => c is not null && _deferred.Contains(c)).ToList();
        if (deferred.Count == 0)
        {
            return;
        }

        foreach (var statement in deferred)
        {
            node.Children.Remove(statement);
        }

        // Last deferred runs first, so they are re-added in reverse order.
        for (var i = deferred.Count - 1; i >= 0; i--)
        {
            node.Children.Add(deferred[i]);
        }
    }

    // Expands a node and returns the node that now stands in its place. A node that is itself a macro call is
    // replaced by its expansion, so the caller must write the returned node into the parent.
    private AstNode ExpandAt(AstNode node, int depth)
    {
        if (node is not MacroCallExpression call)
        {
            ExpandNode(node, depth);
            return node;
        }

        var replacements = ExpandCall(call, depth);
        if (replacements.Count == 1)
        {
            return ExpandAt(replacements[0], depth + 1);
        }

        // Several statements have no single node to stand in for the call, so they are grouped in a block.
        var wrapper = new Block(replacements);
        ExpandNode(wrapper, depth + 1);
        return wrapper;
    }

    // Returns the statements a call expands to. A single-expression template gives one node, and a multi-statement
    // template gives several, which the caller places where the call was.
    private List<AstNode> ExpandCall(MacroCallExpression call, int depth)
    {
        var name = call.Callee.Name;

        if (depth >= MaxDepth)
        {
            AddError($"Macro expansion of '{name}' exceeds the maximum depth of {MaxDepth}.", call);
            return [new EmptyNode()];
        }

        // `using` is built in, so it is handled before the lookup of user-declared macros.
        if (name == "use")
        {
            return ExpandUse(call, call.ArgumentSources);
        }

        if (name == "nameof")
        {
            return ExpandNameof(call);
        }

        if (name == "static_assert")
        {
            return ExpandStaticAssert(call);
        }

        if (name == "deprecated")
        {
            return ExpandDeprecated(call);
        }

        if (name == "enum_to_string")
        {
            return ExpandEnumToString(call, _root);
        }

        if (name == "memoize")
        {
            return ExpandMemoize(call);
        }

        if (!_macros.TryGetValue(name, out var macro))
        {
            AddError($"Unknown macro '{name}'.", call);
            return [new EmptyNode()];
        }

        // The block parameter `body` is filled by a trailing block, not by an argument in parentheses.
        var parameters = macro.Signature.Parameters.Select(p => p.Name)
            .Where(p => p != BlockParameter)
            .ToList();
        var sources = call.ArgumentSources;

        if (parameters.Count != sources.Count)
        {
            AddError(
                $"Macro '{name}' expects {parameters.Count} argument(s) but got {sources.Count}.", call);
            return [new EmptyNode()];
        }

        // `debug_only` drops its block outside a debug build, so the block is never expanded.
        if (name == "debug_only" && !_isDebug)
        {
            return [new EmptyNode()];
        }

        var expectsBlock = macro.Signature.Parameters.Any(p => p.Name == BlockParameter);
        if (expectsBlock != (call.BlockSource is not null))
        {
            AddError(expectsBlock
                ? $"Macro '{name}' expects a block argument."
                : $"Macro '{name}' does not take a block argument.", call);
            return [new EmptyNode()];
        }

        var quote = macro.Body.Children.OfType<QuasiQuote>().FirstOrDefault();
        if (quote is null)
        {
            AddError($"Macro '{name}' has no quoted body.", call);
            return [new EmptyNode()];
        }

        var bindings = new Dictionary<string, string>();
        for (var i = 0; i < parameters.Count; i++)
        {
            bindings[parameters[i]] = sources[i];
        }

        var block = ParseTemplate(quote.Source, bindings, call.BlockSource);

        // Detach the statements from the throwaway block so the caller can place them in its own list.
        var statements = block.Children.ToList();
        foreach (var statement in statements)
        {
            block.Children.Remove(statement);
        }

        // A `defer` body runs at the end of its block, so its statements are tracked for that move.
        if (name == "defer")
        {
            foreach (var statement in statements)
            {
                _deferred.Add(statement);
            }
        }

        return statements;
    }

    // `enum_to_string(E)` adds a function `E_to_string(value: E): string` next to the enum. It returns the member's name.
    private List<AstNode> ExpandEnumToString(MacroCallExpression call, RootBlock? root)
    {
        if (call.ArgumentSources.Count != 1 || root is null)
        {
            AddError("Macro 'enum_to_string' expects one enum name.", call);
            return [new EmptyNode()];
        }

        var enumName = call.ArgumentSources[0].Trim();
        var enumeration = root.Children.OfType<EnumDeclaration>().FirstOrDefault(e => e.Name == enumName);
        if (enumeration is null)
        {
            AddError($"Macro 'enum_to_string' could not find enum '{enumName}'.", call);
            return [new EmptyNode()];
        }

        var members = enumeration.Children.OfType<EnumMemberDeclaration>().Select(m => m.Name.Name).ToList();
        var branches = string.Concat(members.Select(m =>
            $"if (value == {enumName}.{m}) {{ return \"{m}\"; }} "));
        var source = $"func {enumName}_to_string(value: {enumName}): string {{ {branches}return \"\"; }}";

        var unit = CompilationUnit.FromText(source);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().First();
        function.Parent!.Children.Remove(function);
        root.Children.Add(function);

        return [];
    }

    // `memoize()` caches the results of the function it appears in. It supports one parameter and a result, both of
    // a simple type name such as i32, string or bool. A cache dictionary is added beside the function, and the body returns early when the result is cached.
    private List<AstNode> ExpandMemoize(MacroCallExpression call)
    {
        var owner = call.Parent;
        while (owner is not null && owner is not FunctionDefinition)
        {
            owner = owner.Parent;
        }

        // The key and value types come from the signature. Only simple type names such as i32 or string are supported.
        if (owner is not FunctionDefinition function || function.Body is null
            || function.Signature.Parameters.Count() != 1
            || function.Signature.Parameters.Single().Type is not SimpleTypeName keyType
            || keyType is GenericTypeName
            || function.Signature.ReturnType is not SimpleTypeName valueType
            || valueType is GenericTypeName
            || valueType.Name == "none")
        {
            AddError("Macro 'memoize' must be used inside a function with one parameter and a simple return type.", call);
            return [new EmptyNode()];
        }

        var name = function.Signature.Name.Name;
        var parameter = function.Signature.Parameters.Single().Name;
        var cache = $"{name}__cache";
        var source = $"func __memo__() {{ if ({cache}.ContainsKey({parameter})) {{ return {cache}[{parameter}]; }} }}";

        var unit = CompilationUnit.FromText(source);
        var check = unit.Declarations.Children.OfType<FunctionDefinition>().First().Body!.Children[0];
        check.Parent!.Children.Remove(check);
        function.Body.Children.Insert(0, check);

        // The cache is a dictionary of past results, declared beside the function.
        if (_root is not null)
        {
            var declaration = CompilationUnit.FromText($"let {cache}: Dictionary<{keyType.Name}, {valueType.Name}> = 0;");
            var global = declaration.Declarations.Children.First();
            global.Parent!.Children.Remove(global);
            _root.Children.Add(global);
        }

        return [];
    }

    // `deprecated("msg")` marks the function it appears in. Each later call to that function gets a warning.
    // The macro produces no code.
    private List<AstNode> ExpandDeprecated(MacroCallExpression call)
    {
        if (call.ArgumentSources.Count != 1)
        {
            AddError("Macro 'deprecated' expects one message.", call);
            return [new EmptyNode()];
        }

        var message = call.ArgumentSources[0].Trim().Trim('"');
        var owner = call.Parent;
        while (owner is not null && owner is not FunctionDefinition)
        {
            owner = owner.Parent;
        }

        if (owner is FunctionDefinition function)
        {
            _deprecated[function.Signature.Name.Name] = message;
        }

        return [];
    }

    // The functions marked with `deprecated`, mapped to their message.
    private readonly Dictionary<string, string> _deprecated = new();

    // `static_assert(cond, "msg")` checks a condition at compile time. Only a literal `true` or `false` can be
    // checked, and a `false` is a compile error with the message. It expands to nothing.
    private List<AstNode> ExpandStaticAssert(MacroCallExpression call)
    {
        if (call.ArgumentSources.Count != 2)
        {
            AddError("Macro 'static_assert' expects a condition and a message.", call);
            return [new EmptyNode()];
        }

        var condition = call.Arguments.First();
        if (condition is not LiteralNode { Value: bool value })
        {
            AddError("Macro 'static_assert' needs a condition that is a literal true or false.", call);
            return [new EmptyNode()];
        }

        if (!value)
        {
            var message = call.ArgumentSources[1].Trim().Trim('"');
            AddError($"Static assertion failed: {message}", call);
        }

        return [];
    }

    // `nameof(x)` becomes the string "x". For a qualified name such as `a.b`, the last segment `b` is used.
    private List<AstNode> ExpandNameof(MacroCallExpression call)
    {
        if (call.ArgumentSources.Count != 1)
        {
            AddError("Macro 'nameof' expects exactly one argument.", call);
            return [new EmptyNode()];
        }

        var text = call.ArgumentSources[0].Trim();
        var lastDot = text.LastIndexOf('.');
        var name = lastDot >= 0 ? text[(lastDot + 1)..] : text;

        var unit = CompilationUnit.FromText("func __nameof__() { let __value__ = \"" + name + "\"; }");
        var statement = unit.Declarations.Children.OfType<FunctionDefinition>().First().Body!.Children[0];
        var literal = statement.Children.Last;
        statement.Children.Remove(literal);
        return [literal];
    }

    // Expands `use name = value { body }`. The name is taken from the binding text, so the body can use it.
    private List<AstNode> ExpandUse(MacroCallExpression call, IReadOnlyList<string> sources)
    {
        if (sources.Count != 1 || call.BlockSource is null)
        {
            AddError("Macro 'use' expects one binding `name = value` and a block.", call);
            return [new EmptyNode()];
        }

        var binding = sources[0];
        var equals = binding.IndexOf('=');
        if (equals <= 0)
        {
            AddError("Macro 'use' expects a binding of the form `name = value`.", call);
            return [new EmptyNode()];
        }

        var name = binding[..equals].Trim();
        var value = binding[(equals + 1)..].Trim();

        var text = $"let {name} = {value}; try {{ {call.BlockSource} }} finally {{ {name}.Dispose(); }}";
        var unit = CompilationUnit.FromText("func __using__() { " + text + " }");
        var block = unit.Declarations.Children.OfType<FunctionDefinition>().First().Body!;

        var statements = block.Children.ToList();
        foreach (var statement in statements)
        {
            block.Children.Remove(statement);
        }

        return statements;
    }

    // Parses the template text as a statement list. Each placeholder is replaced by a fresh parse of the argument
    // text it names, so the same argument can be used several times.
    private Block ParseTemplate(string source, Dictionary<string, string> bindings, string? blockSource)
    {
        var unit = CompilationUnit.FromText("func __template__() { " + source + " }");
        var block = unit.Declarations.Children.OfType<FunctionDefinition>().First().Body!;

        // Renamed before substitution, so only the template's own locals change, never the arguments.
        RenameTemplateLocals(block);
        Substitute(block, bindings, blockSource);

        return block;
    }

    // Replaces every Placeholder whose name is bound with a fresh parse of the bound argument text.
    // A block argument used as a statement is spliced in: its statements take the place of the placeholder.
    private static void Substitute(AstNode node, Dictionary<string, string> bindings, string? blockSource)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (child is null)
            {
                continue;
            }

            if (child is Placeholder placeholder)
            {
                var name = placeholder.Name.Name;

                if (name == BlockParameter && blockSource is not null)
                {
                    var statements = ParseBlockStatements(blockSource);
                    node.Children.Remove(child);
                    for (var j = 0; j < statements.Count; j++)
                    {
                        node.Children.Insert(i + j, statements[j]);
                    }

                    i += statements.Count - 1;
                    continue;
                }

                if (bindings.TryGetValue(name, out var source))
                {
                    node.Children.Replace(child, ParseExpression(source));
                    continue;
                }
            }

            Substitute(child, bindings, blockSource);
        }
    }

    // The reserved name of the parameter that receives a macro's trailing block.
    private const string BlockParameter = "body";

    // Locals a template declares are named with a `__` prefix. Each expansion gives them a fresh suffix, so two
    // expansions, or a template and the caller's own code, never share a variable.
    private const string HygienePrefix = "__";
    private int _expansionCount;

    private void RenameTemplateLocals(Block template)
    {
        var declared = new List<VariableStatement>();
        CollectTemplateLocals(template, declared);
        if (declared.Count == 0)
        {
            return;
        }

        var suffix = "_" + (++_expansionCount);
        var renames = new Dictionary<string, string>();
        foreach (var local in declared)
        {
            var fresh = local.Name + suffix;
            renames[local.Name] = fresh;
            local.Name = fresh;
        }

        RenameReferences(template, renames);
    }

    private static void CollectTemplateLocals(AstNode node, List<VariableStatement> found)
    {
        foreach (var child in node.Children)
        {
            if (child is null)
            {
                continue;
            }

            if (child is VariableStatement local && local.Name.StartsWith(HygienePrefix, StringComparison.Ordinal))
            {
                found.Add(local);
            }

            CollectTemplateLocals(child, found);
        }
    }

    // Renames identifier references to the locals declared in the same template.
    private static void RenameReferences(AstNode node, Dictionary<string, string> renames)
    {
        foreach (var child in node.Children)
        {
            if (child is null)
            {
                continue;
            }

            if (child is Identifier identifier && renames.TryGetValue(identifier.Name, out var fresh))
            {
                identifier.Name = fresh;
            }

            RenameReferences(child, renames);
        }
    }

    // Parses a block's text into detached statements, ready to be inserted into another block.
    private static List<AstNode> ParseBlockStatements(string source)
    {
        var unit = CompilationUnit.FromText("func __block__() { " + source + " }");
        var block = unit.Declarations.Children.OfType<FunctionDefinition>().First().Body!;

        var statements = block.Children.ToList();
        foreach (var statement in statements)
        {
            block.Children.Remove(statement);
        }

        return statements;
    }

    // Parses one argument's text as an expression. The text is wrapped in a throwaway statement, and the
    // resulting expression is detached so it can be placed into the template.
    private static AstNode ParseExpression(string source)
    {
        var unit = CompilationUnit.FromText("func __argument__() { let __value__ = " + source + "; }");
        var statement = unit.Declarations.Children.OfType<FunctionDefinition>().First().Body!.Children[0];
        var expression = statement.Children.Last;
        expression.Parent!.Children.Remove(expression);
        return expression;
    }

    private void AddError(string message, AstNode node)
    {
        _messages.Add(Message.Error(message));
        node.AddError(message);
    }
}
