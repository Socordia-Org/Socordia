using System.Text;

namespace Socordia.CodeAnalysis.AST.TypeNames;

// The anonymous union `T1 | T2 | ...`: a value of one of the member types. The members are the children, in the order
// they are written. The compiler names the type from the members, so the same members always give the same type.
public class DisjunctionTypeName : TypeName
{
    public DisjunctionTypeName(List<TypeName> members)
    {
        foreach (var member in members)
        {
            Children.Add(member);
        }
    }

    public IEnumerable<TypeName> Members => Children.OfType<TypeName>();

    public override string ToString()
    {
        var builder = new StringBuilder();
        var first = true;
        foreach (var member in Members)
        {
            if (!first)
            {
                builder.Append(" | ");
            }

            // A nested disjunction keeps its grouping parentheses, so the written type round-trips through the display.
            if (member is DisjunctionTypeName)
            {
                builder.Append('(');
                builder.Append(member);
                builder.Append(')');
            }
            else
            {
                builder.Append(member);
            }

            first = false;
        }

        return builder.ToString();
    }
}
