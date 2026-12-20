using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation.Scoping;

public class Scope
{
    private readonly List<ScopeItem> _items = [];
    private readonly List<VariableScopeItem> _variables = [];

    public Scope(Scope? parent)
    {
        Parent = parent;
        TypeAliases = new Dictionary<string, TypeName>();

        if (parent == null)
        {
            Root = this;
        }
        else
        {
            Root = parent.Root;
        }
    }

    public Dictionary<string, TypeName> TypeAliases { get; set; }
    public Scope? Parent { get; set; }
    public Scope Root { get; set; }

    // A block scope is opened by `{ ... }` and closed again when compilation reaches its end. Cleanup on early exits
    // walks up the scope chain and stops at the enclosing block or function scope.
    public bool IsBlockScope { get; set; }

    // The variables declared in this scope, in declaration order, so their destructors can run in reverse order when
    // the scope ends.
    public IReadOnlyList<VariableScopeItem> Variables => _variables;

    public bool Add(ScopeItem item)
    {
        if (_items.FirstOrDefault(_ => _.Name == item.Name) is FunctionScopeItem fsi
            && item is FunctionScopeItem isI)
        {
            fsi.Overloads.AddRange(isI.Overloads);
            return true;
        }

        if (Contains(item.Name))
        {
            return false;
        }

        _items.Add(item);
        if (item is VariableScopeItem variable)
        {
            _variables.Add(variable);
        }

        return true;
    }

    public bool Contains(string name)
    {
        return _items.Any(_ => _.Name == name);
    }

    public Scope CreateChildScope()
    {
        return new Scope(this);
    }

    public IEnumerable<string> GetAllScopeNames()
    {
        var scope = this;
        while (scope != null)
        {
            foreach (var item in scope._items)
            {
                yield return item.Name;
            }

            scope = scope.Parent;
        }
    }

    // The items visible at this point, one per name, with inner declarations shadowing outer ones. Used to compile a
    // deferred cleanup block later with the same names the code could see when the try statement started.
    public IReadOnlyList<ScopeItem> SnapshotItems()
    {
        var result = new List<ScopeItem>();
        var seen = new HashSet<string>();
        for (var scope = this; scope != null; scope = scope.Parent)
        {
            foreach (var item in scope._items)
            {
                if (seen.Add(item.Name))
                {
                    result.Add(item);
                }
            }
        }

        return result;
    }

    public bool TryGet<T>(string name, out T? item)
        where T : ScopeItem
    {
        item = (T)_items.FirstOrDefault(i => i is T && i.Name == name);

        if (item == null && Parent != null)
        {
            if (!Parent.TryGet(name, out item))
            {
                item = null;
            }
        }

        return item != null;
    }

    public object GetFromNode(AstNode node)
    {
        if (node is Identifier id)
        {
            if (TryGet<ScopeItem>(id.Name, out var item))
            {
                return item!;
            }

            node.AddError(id.Name + " not found");
        }

        return null;
    }

    public bool TryGetTypeAlias(string name, out TypeName? type)
    {
        return Root.TypeAliases.TryGetValue(name, out type);
    }
}