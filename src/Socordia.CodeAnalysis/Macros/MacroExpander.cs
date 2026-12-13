using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Message = Socordia.CodeAnalysis.Parsing.Message;
using MessageSeverity = Socordia.CodeAnalysis.Parsing.MessageSeverity;
using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.Macros;

// Expands `#name(args)` calls by parsing the macro template for each call and substituting `$param` placeholders.
// Parsing a fresh template gives every call its own nodes, so no node ends up with two parents.
public sealed class MacroExpander
{
    public const int MaxDepth = 64;

    // The declared macros by name, each with what a call needs to know about it.
    private readonly Dictionary<string, MacroInfo> _infos = new();

    // The compilation unit being expanded. Macros that add top-level declarations, such as `enum_to_string`, use it.
    private RootBlock? _root;

    // The functions marked with `deprecated`, mapped to their message.
    private readonly Dictionary<string, string> _deprecated = new();

    // Statements produced by `defer`, mapped to the expansion they came from, so each `defer` stays one group.
    private readonly Dictionary<AstNode, int> _deferred = new(ReferenceEqualityComparer.Instance);

    // Macros read from referenced libraries, so a local declaration can take precedence over them.
    private readonly HashSet<MacroDeclaration> _referenced = new(ReferenceEqualityComparer.Instance);

    // The document of the unit being expanded. Error positions are computed from it.
    private TextFile? _document;

    private readonly Dictionary<string, Block> _fragments = new(StringComparer.Ordinal);

    // The macros being expanded, innermost last, so an error inside an expansion names the calls it came from.
    private readonly List<string> _expanding = [];

    // Every local a template declares gets a fresh name per expansion, so two expansions, or a template and the
    // caller's own code, never share a variable. A name the caller should see is passed in as a `name` argument.
    private int _expansionCount;

    // Macros implemented here, because they inspect or change the tree around the call instead of pasting a template.
    private readonly Dictionary<string, Func<MacroCallExpression, List<AstNode>>> _builtins;

    private readonly List<Message> _messages;
    private readonly bool _isDebug;

    public MacroExpander(List<Message> messages, bool isDebug)
    {
        _messages = messages;
        _isDebug = isDebug;
        _builtins = new()
        {
            ["use"] = ExpandUse,
            ["nameof"] = ExpandNameof,
            ["static_assert"] = ExpandStaticAssert,
            ["deprecated"] = ExpandDeprecated,
            ["enum_to_string"] = ExpandEnumToString,
            ["memoize"] = ExpandMemoize,
        };
    }

    // True when the build is a debug build. `DebugOnly` macros are dropped otherwise.
    public bool IsDebug => _isDebug;

    // The names of the built-in macros, which a declared macro cannot replace.
    public IEnumerable<string> BuiltinNames => _builtins.Keys;

    // A parameter's declared type names what its argument must be: `expr` takes any expression, `name` a plain
    // identifier and `type` a type name. Any other declared type is an ordinary type, checked later by the compiler.
    private static string? ParameterKind(ParameterDeclaration parameter)
    {
        return parameter.Type is SimpleTypeName { Name: "expr" or "name" or "type" } kind ? kind.Name : null;
    }

    // Reports an argument that does not match its parameter's kind. Returns false when the argument is rejected.
    private bool CheckParameterKind(ParameterDeclaration parameter, string argument, MacroCallExpression call)
    {
        var kind = ParameterKind(parameter);
        var text = argument.Trim();

        var ok = kind switch
        {
            "name" => text.Length > 0 && text.All(c => char.IsLetterOrDigit(c) || c == '_') && !char.IsDigit(text[0]),
            "type" => text.Length > 0 && (char.IsLetter(text[0]) || text[0] == '_'),
            _ => true
        };

        if (!ok)
        {
            AddError($"Argument '{text}' for parameter '{parameter.Name}' must be a {kind}.", call);
        }

        return ok;
    }

    // True when the call names a typed macro that is declared in this compilation. `typeof` is built into the body
    // compilation, so it is kept in the tree as well.
    private bool IsTypedCall(MacroCallExpression call)
    {
        if (call.Callee.Name == "typeof")
        {
            return true;
        }

        return _infos.TryGetValue(call.Callee.Name, out var info) && info.IsTyped;
    }

    // The parameter names of a macro, in order, or none when the macro is unknown.
    public IReadOnlyList<string> ParameterNames(string name)
    {
        return _infos.TryGetValue(name, out var info)
            ? info.ValueParameters.Select(p => p.Name).ToList()
            : [];
    }

    // Expands a typed macro call whose body is compile-time code. The argument types decide which branch runs, and the
    // chosen quotation is parsed with the argument text substituted, so the result is the code the call stands for.
    public List<AstNode>? ExpandTypedBody(MacroCallExpression call, IReadOnlyDictionary<string, string> argumentTypes)
    {
        if (!_infos.TryGetValue(call.Callee.Name, out var info))
        {
            return null;
        }

        var parameters = info.ValueParameters.Select(p => p.Name).ToList();
        var bindings = new Dictionary<string, string>();
        for (var i = 0; i < parameters.Count && i < call.ArgumentSources.Count; i++)
        {
            bindings[parameters[i]] = call.ArgumentSources[i];
        }

        // The argument types are known here, so a parameter declared with an ordinary type (not `expr`, `name`,
        // `type` or `block`) is checked against its argument.
        foreach (var parameter in info.ValueParameters)
        {
            if (ParameterKind(parameter) is null && parameter.Type is SimpleTypeName { Name: not "obj" } declared
                && argumentTypes.TryGetValue(parameter.Name, out var actual)
                && !CompileTimeEvaluator.SameType(declared.Name, actual))
            {
                AddError($"Argument for parameter '{parameter.Name}' of macro '{call.Callee.Name}' must be "
                         + $"'{declared.Name}', but is '{CompileTimeEvaluator.Normalize(actual)}'.", call);
                return null;
            }
        }

        var known = new Dictionary<string, string>(argumentTypes)
        {
            [CompileTimeEvaluator.IsDebugKey] = _isDebug ? "true" : "false"
        };
        var source = CompileTimeEvaluator.Expand(info.Declaration.Body, known);
        if (source is null)
        {
            return null;
        }

        var template = ParseTemplate(source, bindings, info.BlockParameter, call.BlockSource, call);
        return template is null ? null : Detach(template);
    }

    // Only this call is expanded as typed. A typed call inside its expansion stays in the tree for the body compilation.
    public List<AstNode> ExpandTypedCall(MacroCallExpression call)
    {
        return ExpandCall(call, 0, expandTyped: true);
    }

    // Collects the macros declared in a compilation unit. A macro from a referenced library (`fromReference`) never
    // replaces one of this compilation: the local one wins, with a warning. Two local macros with one name are an error.
    // Functions marked with `#deprecated` are collected here too, so a call before the declaration is warned about.
    public void Collect(RootBlock root, bool fromReference = false)
    {
        foreach (var macro in root.Children.OfType<MacroDeclaration>())
        {
            var name = macro.Signature.Name.Name;
            if (_builtins.ContainsKey(name))
            {
                AddError($"Macro '{name}' is built in and cannot be declared.", macro);
                continue;
            }

            if (_infos.TryGetValue(name, out var existing))
            {
                var existingIsReference = _referenced.Contains(existing.Declaration);
                // A library macro may not be replaced by a local one, and a local one may not be replaced by a library
                // one. Either way the name is taken, so the conflict is an error at the library's declaration.
                if (fromReference && !existingIsReference)
                {
                    AddError($"Macro '{name}' is already declared in this compilation. Rename the macro in the referenced library.", macro);
                    continue;
                }

                if (!fromReference && !existingIsReference)
                {
                    AddError($"Macro '{name}' is declared more than once.", macro);
                    continue;
                }

                // A local macro may not replace one from a referenced library. The conflict is reported at the local
                // declaration, and the library's macro is kept.
                if (!fromReference)
                {
                    AddError($"Macro '{name}' is already declared in a referenced library. Rename this macro.", macro);
                    continue;
                }
            }

            var info = MacroInfo.For(macro);
            foreach (var unknown in info.BuiltIns.Where(b => !MacroInfo.KnownBuiltIns.Contains(b)))
            {
                AddError($"Macro '{name}' requests the unknown built-in behaviour '{unknown}'. Known: "
                         + string.Join(", ", MacroInfo.KnownBuiltIns) + ".", macro);
            }

            _infos[name] = info;
            if (fromReference)
            {
                _referenced.Add(macro);
            }
        }

        CollectDeprecated(root);
    }

    public void Expand(RootBlock root, TextFile? document = null)
    {
        _root = root;
        _document = document;
        ExpandNode(root, 0);
        WarnDeprecatedCalls(root);
    }

    // Expands every macro call in the subtree. A call replaced by its expansion is expanded again at the next
    // depth, so recursive macros hit MaxDepth instead of being skipped.
    // The rest of a block after a `defer` is wrapped, so the deferred statements run when the block is left.
    private void ExpandNode(AstNode node, int depth)
    {
        ExpandChildren(node, depth);
        WrapDeferred(node);
    }

    // Records each function whose body contains `#deprecated("msg")`, with its message.
    private void CollectDeprecated(RootBlock root)
    {
        foreach (var function in root.Children.OfType<FunctionDefinition>())
        {
            var marker = function.Body?.Children.OfType<MacroCallExpression>()
                .FirstOrDefault(c => c.Callee.Name == "deprecated" && c.ArgumentSources.Count == 1);
            if (marker is not null)
            {
                _deprecated[function.Signature.Name.Name] = marker.ArgumentSources[0].Trim().Trim('"');
            }
        }
    }

    // Every call to a function marked `deprecated` gets a warning with the function's message, wherever it appears.
    // A deprecated function calling itself is not warned about.
    private void WarnDeprecatedCalls(AstNode node, string? insideFunction = null)
    {
        if (_deprecated.Count == 0)
        {
            return;
        }

        foreach (var child in node.Children)
        {
            if (child is null)
            {
                continue;
            }

            var function = child is FunctionDefinition f ? f.Signature.Name.Name : insideFunction;
            if (child is CallExpression call && call.Callee.Name != insideFunction
                && _deprecated.TryGetValue(call.Callee.Name, out var message))
            {
                _messages.Add(Warning($"Call to deprecated function '{call.Callee.Name}': {message}", call));
            }

            WarnDeprecatedCalls(child, function);
        }
    }

    // The children are rebuilt in one pass when a call is among them. Removing and inserting one child at a time
    // searches the whole list each time, which made a block with thousands of calls quadratic.
    private void ExpandChildren(AstNode node, int depth)
    {
        var children = node.Children.ToList();
        if (!children.Any(c => c is MacroCallExpression call && !IsTypedCall(call)))
        {
            foreach (var child in children)
            {
                if (child is not null && child is not MacroCallExpression)
                {
                    ExpandNode(child, depth);
                }
            }

            return;
        }

        // A call is expanded while it is still in the tree, because some expansions look at its parent. The
        // results are placed afterwards.
        var result = new List<AstNode?>(children.Count);
        foreach (var child in children)
        {
            // A typed call is left as it is: the body compilation expands it once the argument's type is known.
            if (child is not MacroCallExpression call || IsTypedCall(call))
            {
                if (child is not null and not MacroCallExpression)
                {
                    ExpandNode(child, depth);
                }

                result.Add(child);
                continue;
            }

            // A call may expand to several statements. They take the call's place in order, and each one is
            // expanded in turn, so a call produced by an expansion is handled too.
            var replacements = ExpandCall(call, depth);
            var holder = new Block(replacements);

            _expanding.Add(call.Callee.Name);
            foreach (var replacement in replacements.ToList())
            {
                var expanded = ExpandAt(replacement, depth + 1);
                if (!ReferenceEquals(expanded, replacement))
                {
                    holder.Children.Replace(replacement, expanded);
                }
            }

            _expanding.RemoveAt(_expanding.Count - 1);

            var expandedStatements = holder.Children.ToList();
            holder.Children.Clear();
            result.AddRange(expandedStatements);
        }

        // The node's own expansion may have changed its children, for example by `memoize` inserting a check.
        // Children that are not part of the original list keep their place at the front.
        var added = node.Children.Where(c => c is not null && !children.Contains(c)).ToList();
        node.Children.Clear();
        node.Children.Add(added.Concat(result.Where(c => c is not null)).Cast<AstNode>());
    }

    // `defer { d } rest` becomes `try { rest } finally { d }`, so `d` also runs when `rest` returns, throws or breaks.
    // Later defers are wrapped inside earlier ones, so the last one runs first.
    private void WrapDeferred(AstNode node)
    {
        if (_deferred.Count == 0 || node is not Block)
        {
            return;
        }

        var children = node.Children.ToList();
        var start = children.FindIndex(c => c is not null && _deferred.ContainsKey(c));
        if (start < 0)
        {
            return;
        }

        var group = _deferred[children[start]];
        var end = start;
        while (end < children.Count && children[end] is not null
               && _deferred.TryGetValue(children[end], out var g) && g == group)
        {
            end++;
        }

        var deferred = children.GetRange(start, end - start);
        var rest = children.Skip(end).ToList();
        foreach (var statement in deferred)
        {
            node.Children.Remove(statement);
            _deferred.Remove(statement);
        }

        foreach (var statement in rest)
        {
            node.Children.Remove(statement);
        }

        // A `defer` at the end of its block has nothing to wait for, so its statements run in place.
        if (rest.Count == 0)
        {
            node.Children.Add(deferred);
            return;
        }

        var tryBlock = new Block(rest);
        WrapDeferred(tryBlock);
        node.Children.Add(new TryStatement(tryBlock, [], new Block(deferred)));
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
        _expanding.Add(call.Callee.Name);
        try
        {
            if (replacements.Count == 1)
            {
                return ExpandAt(replacements[0], depth + 1);
            }

            // Several statements have no single node to stand in for the call, so they are grouped in a block.
            var wrapper = new Block(replacements);
            ExpandNode(wrapper, depth + 1);
            return wrapper;
        }
        finally
        {
            _expanding.RemoveAt(_expanding.Count - 1);
        }
    }

    // Returns the statements a call expands to. A single-expression template gives one node, and a multi-statement
    // template gives several, which the caller places where the call was.
    private List<AstNode> ExpandCall(MacroCallExpression call, int depth, bool expandTyped = false)
    {
        var name = call.Callee.Name;

        if (depth >= MaxDepth)
        {
            AddError($"Macro expansion of '{name}' exceeds the maximum depth of {MaxDepth}.", call);
            return [new EmptyNode()];
        }

        // Built-in macros are written in C#, because they inspect or change the tree around the call.
        if (_builtins.TryGetValue(name, out var builtin))
        {
            return builtin(call);
        }

        if (!_infos.TryGetValue(name, out var info))
        {
            AddError($"Unknown macro '{name}'.", call);
            return [new EmptyNode()];
        }

        var macro = info.Declaration;

        // A typed macro needs the argument's type, which only exists after type checking. Its call is kept in the
        // tree, so the body compilation can expand it once the type is known. ExpandTypedCall does that expansion.
        if (info.IsTyped && !expandTyped)
        {
            return [call];
        }

        // The `block` parameter is filled by a trailing block, not by an argument in parentheses.
        var declared = info.ValueParameters;
        var parameters = declared.Select(p => p.Name).ToList();
        var sources = call.ArgumentSources;

        if (parameters.Count != sources.Count)
        {
            AddError(
                $"Macro '{name}' expects {parameters.Count} argument(s) but got {sources.Count}.", call);
            return [new EmptyNode()];
        }

        // Each argument must match the kind its parameter declares, so a wrong argument is reported at the call.
        for (var i = 0; i < declared.Count; i++)
        {
            if (!CheckParameterKind(declared[i], sources[i], call))
            {
                return [new EmptyNode()];
            }
        }

        // A `DebugOnly` macro, such as `debug_only`, drops its expansion outside a debug build.
        if (info.IsDebugOnly && !_isDebug)
        {
            return [new EmptyNode()];
        }

        var blockName = info.BlockParameter;
        var expectsBlock = blockName is not null;
        if (expectsBlock != (call.BlockSource is not null))
        {
            AddError(expectsBlock
                ? $"Macro '{name}' expects a block argument."
                : $"Macro '{name}' does not take a block argument.", call);
            return [new EmptyNode()];
        }

        var quote = info.Quote;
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

        var block = ParseTemplate(quote.Source, bindings, blockName, call.BlockSource, call,
            hoist: call is { HasParent: true, Parent: Block });
        if (block is null)
        {
            return [new EmptyNode()];
        }

        var statements = Detach(block);

        // A `Deferred` macro, such as `defer`, runs its statements when the enclosing block is left.
        if (info.IsDeferred)
        {
            var group = ++_expansionCount;
            foreach (var statement in statements)
            {
                _deferred[statement] = group;
            }
        }

        return statements;
    }

    // `enum_to_string(E)` adds a function `E_to_string(value: E): string` next to the enum. It returns the member's name.
    private List<AstNode> ExpandEnumToString(MacroCallExpression call)
    {
        var root = _root;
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

        var function = ParseDeclaration<FunctionDefinition>(source, call);
        if (function is not null)
        {
            root.Children.Add(function);
        }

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

        // Every result is stored before it is returned, so the next call with the same argument finds it.
        StoreResultsInCache(function.Body, cache, parameter, call);

        var check = ParseFragment(
            $"if ({cache}.ContainsKey({parameter})) {{ return {cache}[{parameter}]; }}", call, "the cache check");
        if (check is null)
        {
            return [new EmptyNode()];
        }

        function.Body.Children.Insert(0, Detach(check)[0]);

        // The cache is a dictionary of past results, declared beside the function and created empty.
        if (_root is not null)
        {
            var global = ParseDeclaration<VariableStatement>(
                $"let {cache}: Dictionary<{keyType.Name}, {valueType.Name}> = Dictionary::new();", call);
            if (global is not null)
            {
                _root.Children.Add(global);
            }
        }

        return [];
    }

    // Replaces each `return value;` by `let r = value; cache[p] = r; return r;`. The local's name contains `$`, which
    // source code cannot use, so it never clashes with the function's own names.
    private void StoreResultsInCache(AstNode node, string cache, string parameter, MacroCallExpression call)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (child is null)
            {
                continue;
            }

            if (child is ReturnStatement ret && ret.Value is not EmptyNode)
            {
                var store = ParseFragment($"let __result = 0; {cache}[{parameter}] = __result; return __result;",
                    call, "the cache store");
                if (store is null)
                {
                    return;
                }

                RenameReferences(store, new Dictionary<string, string> { ["__result"] = FreshName("result") });
                var statements = Detach(store);
                var value = ret.Value;
                ret.Children.Remove(value);
                var local = (VariableStatement)statements[0];
                local.Children.Replace(local.Initializer, value);

                node.Children.Remove(child);
                for (var j = 0; j < statements.Count; j++)
                {
                    node.Children.Insert(i + j, statements[j]);
                }

                i += statements.Count - 1;
                continue;
            }

            StoreResultsInCache(child, cache, parameter, call);
        }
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

        // The mark itself was recorded by Collect, so the macro only checks its argument and leaves no code.
        return [];
    }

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

        return [new LiteralNode(name)];
    }

    // Expands `use name = value { body }`. The name is taken from the binding text, so the body can use it.
    private List<AstNode> ExpandUse(MacroCallExpression call)
    {
        var sources = call.ArgumentSources;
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
        var block = ParseFragment(text, call, "the binding");
        return block is null ? [new EmptyNode()] : Detach(block);
    }

    // Parses statements generated or quoted by a macro as the body of a throwaway function. Parse errors are reported
    // at the call, so a broken template or argument is an error instead of a silently wrong tree. Null on error.
    // Each text is parsed once. Later uses of the same template, argument or block get a copy of the parsed tree,
    // which is much cheaper than parsing again, and the copy can be changed without affecting the cached tree.
    private Block? ParseFragment(string statements, MacroCallExpression call, string what)
    {
        if (!_fragments.TryGetValue(statements, out var cached))
        {
            var unit = CompilationUnit.FromText("func __fragment__() { " + statements + " }");
            var errors = unit.Messages.Where(m => m.Severity == MessageSeverity.Error).ToList();
            var body = unit.Declarations.Children.OfType<FunctionDefinition>().FirstOrDefault()?.Body;

            if (errors.Count > 0 || body is null)
            {
                var detail = errors.Count > 0 ? errors[0].Text : "no statements";
                AddError($"Macro '{call.Callee.Name}': {what} does not parse: {detail}", call);
                return null;
            }

            body.Parent.Children.Remove(body);
            cached = body;
            _fragments[statements] = cached;
        }

        return AstCloner.Clone(cached);
    }

    // Parses one generated top-level declaration, detached so it can be added to the compilation unit.
    private T? ParseDeclaration<T>(string source, MacroCallExpression call) where T : AstNode
    {
        var unit = CompilationUnit.FromText(source);
        var errors = unit.Messages.Where(m => m.Severity == MessageSeverity.Error).ToList();
        var declaration = unit.Declarations.Children.OfType<T>().FirstOrDefault();

        if (errors.Count > 0 || declaration is null)
        {
            var detail = errors.Count > 0 ? errors[0].Text : "no declaration";
            AddError($"Macro '{call.Callee.Name}': the generated declaration does not parse: {detail}", call);
            return null;
        }

        unit.Declarations.Children.Remove(declaration);
        return declaration;
    }

    // Detaches the statements of a parsed fragment, so the caller can place them in its own list.
    private static List<AstNode> Detach(Block block)
    {
        var statements = block.Children.ToList();
        foreach (var statement in statements)
        {
            block.Children.Remove(statement);
        }

        return statements;
    }

    // Parses the template text as a statement list. Each placeholder is replaced by a fresh parse of the argument
    // text it names, so the same argument can be used several times. Null when the template or an argument is broken.
    // `hoist` is set for a call in statement position, where the template can start with locals for its arguments.
    private Block? ParseTemplate(string source, Dictionary<string, string> bindings, string? blockName,
        string? blockSource, MacroCallExpression call, bool hoist = false)
    {
        var block = ParseFragment(source, call, "the template");
        if (block is null)
        {
            return null;
        }

        // Renamed before substitution, so only the template's own locals change, never the arguments.
        RenameTemplateLocals(block);

        var prelude = new List<AstNode>();
        if (hoist && !HoistArguments(block, bindings, call, prelude))
        {
            return null;
        }

        if (!Substitute(block, bindings, blockName, blockSource, call))
        {
            return null;
        }

        for (var i = prelude.Count - 1; i >= 0; i--)
        {
            block.Children.Insert(0, prelude[i]);
        }

        return block;
    }

    // An argument that a template would evaluate more than once, because its placeholder occurs several times or
    // inside a loop, is evaluated once into a local, and the placeholders read the local. Plain names and literals
    // have no effects and stay inline, as do `expr`, `name` and `type` parameters, which are meant to be pasted, and
    // assignment targets such as `$a = …` in `swap`, which must stay the caller's variable.
    // Returns false when an argument does not parse.
    private bool HoistArguments(Block template, Dictionary<string, string> bindings, MacroCallExpression call,
        List<AstNode> prelude)
    {
        if (!_infos.TryGetValue(call.Callee.Name, out var info))
        {
            return true;
        }

        var uses = new Dictionary<string, (int Count, bool InLoop, bool Assigned)>();
        CountPlaceholders(template, uses, inLoop: false);

        var arguments = call.Arguments.ToList();
        var parameters = info.ValueParameters;
        var locals = new Dictionary<string, string>();

        for (var i = 0; i < parameters.Count && i < arguments.Count; i++)
        {
            var parameter = parameters[i];
            if (!uses.TryGetValue(parameter.Name, out var use)
                || use is { Count: <= 1, InLoop: false }
                || use.Assigned
                || ParameterKind(parameter) is not null
                || arguments[i] is Identifier or LiteralNode)
            {
                continue;
            }

            var value = ParseExpression(bindings[parameter.Name], call);
            if (value is null)
            {
                return false;
            }

            var local = FreshName(parameter.Name);
            prelude.Add(new VariableStatement(local, new NoTypeName(), value, false));
            locals[parameter.Name] = local;
        }

        if (locals.Count > 0)
        {
            ReplacePlaceholders(template, locals);
        }

        return true;
    }

    // Replaces the placeholders of hoisted parameters by a reference to the local that holds the argument.
    private static void ReplacePlaceholders(AstNode node, Dictionary<string, string> locals)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (child is null)
            {
                continue;
            }

            if (child is Placeholder placeholder && locals.TryGetValue(placeholder.Name.Name, out var local))
            {
                node.Children.Replace(child, new Identifier(local));
                continue;
            }

            ReplacePlaceholders(child, locals);
        }
    }

    private static void CountPlaceholders(AstNode node, Dictionary<string, (int Count, bool InLoop, bool Assigned)> uses,
        bool inLoop)
    {
        foreach (var child in node.Children)
        {
            if (child is null)
            {
                continue;
            }

            if (child is Placeholder placeholder)
            {
                var name = placeholder.Name.Name;
                var assigned = node is BinaryOperatorExpression { Operator: "=" } assignment
                    && ReferenceEquals(assignment.Left, child);
                uses.TryGetValue(name, out var use);
                uses[name] = (use.Count + 1, use.InLoop || inLoop, use.Assigned || assigned);
                continue;
            }

            var loop = child is WhileStatement or DoWhileStatement or ForStatement;
            CountPlaceholders(child, uses, inLoop || loop);
        }
    }

    // Replaces every Placeholder whose name is bound with a fresh parse of the bound argument text.
    // A block argument used as a statement is spliced in: its statements take the place of the placeholder.
    // Returns false when an argument does not parse.
    private bool Substitute(AstNode node, Dictionary<string, string> bindings, string? blockName,
        string? blockSource, MacroCallExpression call)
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

                if (name == blockName && blockSource is not null)
                {
                    var parsed = ParseFragment(blockSource, call, "the block argument");
                    if (parsed is null)
                    {
                        return false;
                    }

                    var statements = Detach(parsed);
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
                    var expression = ParseExpression(source, call);
                    if (expression is null)
                    {
                        return false;
                    }

                    node.Children.Replace(child, expression);
                    continue;
                }
            }

            if (!Substitute(child, bindings, blockName, blockSource, call))
            {
                return false;
            }
        }

        return true;
    }

    // A name for a generated local. It contains `$`, which the lexer does not accept in identifiers, so no source
    // name, and no other expansion, can use it.
    private string FreshName(string hint)
    {
        return $"{hint.TrimStart('_')}${++_expansionCount}";
    }

    private void RenameTemplateLocals(Block template)
    {
        var declared = new List<VariableStatement>();
        CollectTemplateLocals(template, declared);
        if (declared.Count == 0)
        {
            return;
        }

        var renames = new Dictionary<string, string>();
        foreach (var local in declared)
        {
            if (!renames.ContainsKey(local.Name))
            {
                renames[local.Name] = FreshName(local.Name);
            }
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

            if (child is VariableStatement local)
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

            // A placeholder names a parameter, not a local, so its name is never renamed.
            if (child is Placeholder)
            {
                continue;
            }

            if (child is Identifier identifier && renames.TryGetValue(identifier.Name, out var fresh))
            {
                identifier.Name = fresh;
            }
            else if (child is VariableStatement local && renames.TryGetValue(local.Name, out var freshLocal))
            {
                local.Name = freshLocal;
            }

            RenameReferences(child, renames);
        }
    }

    // Parses one argument's text as an expression. The text is wrapped in a throwaway statement, and the
    // resulting expression is detached so it can be placed into the template. Null when it does not parse.
    private AstNode? ParseExpression(string source, MacroCallExpression call)
    {
        var block = ParseFragment("let __value__ = " + source + ";", call, $"the argument '{source.Trim()}'");
        if (block?.Children.FirstOrDefault() is not VariableStatement statement)
        {
            return null;
        }

        var expression = statement.Initializer;
        statement.Children.Remove(expression);
        return expression;
    }

    // Reported once, as a driver message with the position of the node, or of the nearest enclosing node that has
    // one. A node from an expansion has no position of its own, so the call it came from is named.
    private void AddError(string message, AstNode node)
    {
        var text = message + ExpansionContext();
        var position = PositionOf(node);
        _messages.Add(position is null ? Message.Error(text) : Message.Error(text, position));
    }

    private Message Warning(string message, AstNode node)
    {
        var position = PositionOf(node);
        return position is null ? Message.Warning(message) : Message.Warning(message, position);
    }

    private string ExpansionContext()
    {
        if (_expanding.Count == 0)
        {
            return string.Empty;
        }

        // A deep chain, such as a recursive macro, is shortened to its outermost and innermost calls.
        var names = _expanding.Select(n => $"'#{n}'").ToList();
        if (names.Count > 3)
        {
            names = [names[0], "…", names[^1]];
        }

        return " (in expansion of " + string.Join(" → ", names) + ")";
    }

    private TextFilePosition? PositionOf(AstNode node)
    {
        if (_document is null)
        {
            return null;
        }

        AstNode? current = node;
        while (current is not null && current.Span is null)
        {
            current = current.HasParent ? current.Parent : null;
        }

        if (current?.Span is not { } span)
        {
            return null;
        }

        var text = _document.Text.ToString();
        var start = Math.Clamp(span.Start, 0, text.Length);
        var line = 0;
        var lineStart = 0;
        for (var i = 0; i < start; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return _document.SafePosition(start, span.End - span.Start, line, start - lineStart);
    }
}
