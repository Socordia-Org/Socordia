using System.Linq.Expressions;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A tree built in Socordia is read as a System.Linq.Expressions tree by C#, and a C# tree is run by Socordia.
public class ExpressionInteropTests
{
    private static readonly Lazy<Type> Globals = new(() =>
        CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-interop.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionInteropOut"))));

    [Fact]
    public void TreeBuiltInSocordia_IsReadAsAnExpressionByCSharp()
    {
        var tree = Assert.IsAssignableFrom<Expression<Func<int, int>>>(
            Globals.Value.GetMethod("builtTree", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));

        // The body is the multiplication the tree was built from, so C# sees its node type and operands.
        Assert.Equal(ExpressionType.Multiply, tree.Body.NodeType);
        Assert.Equal(21, tree.Compile()(7));
    }

    // A query provider receives the Socordia predicate as an expression tree, and does not evaluate the lambda itself.
    [Fact]
    public void TreeBuiltInSocordia_ReachesAnIQueryableProviderAsAnExpression()
    {
        var predicate = Assert.IsAssignableFrom<Expression<Func<int, bool>>>(
            Globals.Value.GetMethod("predicateOf", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
        var provider = new RecordingQueryable<int>([1, 2, 3, 4]);

        var result = provider.Where(predicate).ToList();

        Assert.Same(predicate, provider.Received);
        Assert.Equal(new[] { 3, 4 }, result);
    }

    // An IQueryable whose provider records the predicate of each Where call, then evaluates the query over the source.
    private sealed class RecordingQueryable<T> : IQueryable<T>, IQueryProvider
    {
        private readonly IQueryable<T> source;
        private readonly Expression expression;
        public LambdaExpression? Received { get; private set; }

        public RecordingQueryable(IEnumerable<T> items)
            : this(items.AsQueryable(), null!) { }

        private RecordingQueryable(IQueryable<T> source, Expression? expression)
        {
            this.source = source;
            this.expression = expression ?? Expression.Constant(this);
        }

        public Type ElementType => typeof(T);
        public Expression Expression => expression;
        public IQueryProvider Provider => this;
        public IEnumerator<T> GetEnumerator() => Execute<IEnumerable<T>>(expression).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        public IQueryable CreateQuery(Expression expression) => throw new NotSupportedException();

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
        {
            if (expression is MethodCallExpression { Arguments.Count: 2 } call
                && call.Arguments[1] is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression predicate })
            {
                Received = predicate;
            }

            // The query shares this provider, so the recorded predicate is the one the enumeration applies.
            return (IQueryable<TElement>)(object)this;
        }

        public object? Execute(Expression expression) => throw new NotSupportedException();

        public TResult Execute<TResult>(Expression expression)
        {
            var filtered = Received is { } predicate
                ? source.Where((Expression<Func<T, bool>>)predicate)
                : source;
            return (TResult)(object)filtered;
        }
    }

    [Fact]
    public void CSharpTree_IsRunBySocordia()
    {
        Expression<Func<int, int>> given = n => n + 10;

        var result = Globals.Value.GetMethod("runsGivenTree", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [given]);

        Assert.Equal(14, result);
    }
}
