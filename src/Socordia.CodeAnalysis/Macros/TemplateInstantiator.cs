using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.Macros;

// Turns a macro template into the statements of one call. Each parsed text is cached and copied per use, arguments
// that would be evaluated more than once are bound to locals, and every local the template declares is renamed so
// expansions never share a variable. Errors are reported through the callback the expander passes in.
internal sealed class TemplateInstantiator
{
    private readonly Action<string, AstNode> _addError;
    private readonly Dictionary<string, Block> _fragments = new(StringComparer.Ordinal);
    private int _expansionCount;

    public TemplateInstantiator(Action<string, AstNode> addError)
    {
        _addError = addError;
    }

    // A number no other generated name or group has used, so names and defer groups never collide.
    public int NextId() => ++_expansionCount;

    // A parameter's declared type names what its argument must be: 'expr' takes any expression, 'name' a plain
    // identifier and 'type' a type name.
    internal static string? ParameterKind(ParameterDeclaration parameter)
    {
        return parameter.Type is SimpleTypeName { Name: "expr" or "name" or "type" } kind ? kind.Name : null;
    }

    private void AddError(string message, AstNode node) => _addError(message, node);
    // Parses statements generated or quoted by a macro as the body of a throwaway function. Parse errors are reported
    // at the call, so a broken template or argument is an error instead of a silently wrong tree. Null on error.
    // Each text is parsed once. Later uses of the same template, argument or block get a copy of the parsed tree,
    // which is much cheaper than parsing again, and the copy can be changed without affecting the cached tree.
    internal Block? ParseFragment(string statements, MacroCallExpression call, string what)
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
    internal T? ParseDeclaration<T>(string source, MacroCallExpression call) where T : AstNode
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
    internal static List<AstNode> Detach(Block block)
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
    internal Block? ParseTemplate(IReadOnlyDictionary<string, MacroInfo> macros, string source, Dictionary<string, string> bindings, string? blockName,
        string? blockSource, MacroCallExpression call, bool hoist = false, bool blockIsLambda = false)
    {
        var block = ParseFragment(source, call, "the template");
        if (block is null)
        {
            return null;
        }

        // Renamed before substitution, so only the template's own locals change, never the arguments.
        RenameTemplateLocals(block);

        var prelude = new List<AstNode>();
        if (hoist && !HoistArguments(macros, block, bindings, call, prelude))
        {
            return null;
        }

        if (!Substitute(block, bindings, blockName, blockSource, call, blockIsLambda))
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
    private bool HoistArguments(IReadOnlyDictionary<string, MacroInfo> macros, Block template, Dictionary<string, string> bindings, MacroCallExpression call,
        List<AstNode> prelude)
    {
        if (!macros.TryGetValue(call.Callee.Name, out var info))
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
        string? blockSource, MacroCallExpression call, bool blockIsLambda)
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

                if (name == blockName && blockSource is not null && blockIsLambda)
                {
                    // A `lambda` parameter takes the block as a zero-argument lambda, so it is one expression.
                    var lambda = ParseExpression($"() => {{ {blockSource} }}", call);
                    if (lambda is null)
                    {
                        return false;
                    }

                    node.Children.Replace(child, lambda);
                    continue;
                }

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

            if (!Substitute(child, bindings, blockName, blockSource, call, blockIsLambda))
            {
                return false;
            }
        }

        return true;
    }

    // A name for a generated local. It contains `$`, which the lexer does not accept in identifiers, so no source
    // name, and no other expansion, can use it.
    internal string FreshName(string hint)
    {
        return $"{hint.TrimStart('_')}${NextId()}";
    }

    private void RenameTemplateLocals(Block template)
    {
        var declared = new List<string>();
        CollectTemplateLocals(template, declared);
        if (declared.Count == 0)
        {
            return;
        }

        var renames = new Dictionary<string, string>();
        foreach (var name in declared)
        {
            if (!renames.ContainsKey(name))
            {
                renames[name] = FreshName(name);
            }
        }

        RenameReferences(template, renames);
    }

    private static void CollectTemplateLocals(AstNode node, List<string> found)
    {
        foreach (var child in node.Children)
        {
            if (child is null)
            {
                continue;
            }

            switch (child)
            {
                case VariableStatement local:
                    found.Add(local.Name);
                    break;

                // A destructuring declaration declares every name it lists, so they are renamed like plain locals.
                case DeconstructionStatement deconstruction:
                    found.AddRange(deconstruction.Names.Select(name => name.Name));
                    break;
            }

            CollectTemplateLocals(child, found);
        }
    }

    // Renames identifier references to the locals declared in the same template.
    internal static void RenameReferences(AstNode node, Dictionary<string, string> renames)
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
    internal AstNode? ParseExpression(string source, MacroCallExpression call)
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
}
