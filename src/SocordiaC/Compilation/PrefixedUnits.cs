namespace SocordiaC.Compilation;

// The state of one compilation's prefix pass: which units of the module accept a prefix, and which units the pass
// synthesized. The registry belongs to the driver, so two compilations never see each other's units.
public sealed class PrefixedUnits
{
    // The members of every `prefixed` unit group, by the namespace the group is declared in.
    private readonly Dictionary<string, HashSet<string>> _members = new(StringComparer.Ordinal);

    // The synthesized units of this compilation, in the order they were created.
    private readonly List<PrefixedUnit> _created = [];

    // The written name behind each created type, keyed by namespace and type name, to report two units that would
    // both become `KiloWatt`.
    private readonly Dictionary<string, string> _byType = new(StringComparer.Ordinal);

    public IReadOnlyList<PrefixedUnit> Created => _created;

    public void MarkMember(string ns, string unitName)
    {
        if (!_members.TryGetValue(ns, out var members))
        {
            _members[ns] = members = new HashSet<string>(StringComparer.Ordinal);
        }

        members.Add(unitName);
    }

    // Whether a unit of this compilation belongs to a `prefixed` group. A unit name is not repeated across the groups
    // of one program, so the namespace of the group does not have to match the namespace of the use.
    public bool IsMember(string unitName) => _members.Values.Any(members => members.Contains(unitName));

    public bool TryGetUnit(string ns, string typeName, out string unitName) =>
        _byType.TryGetValue(KeyOf(ns, typeName), out unitName!);

    public void Add(PrefixedUnit unit)
    {
        _created.Add(unit);
        _byType[KeyOf(unit.Namespace, unit.TypeName)] = unit.Name;
    }

    private static string KeyOf(string ns, string typeName) => ns + "." + typeName;
}