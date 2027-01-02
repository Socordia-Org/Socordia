using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class CompositeMixinTests
{
    private static Type Compile()
    {
        var source = Path.Combine(Path.GetTempPath(), $"composite_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            class Group includes Composite<string>
            {
            }
            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]));
        return assembly.GetTypes().Single(type => type.Name == "Group");
    }

    private static Delegate Handler(Type handlerType, Action<string> action) =>
        Delegate.CreateDelegate(handlerType, action.Target, action.Method);

    [Fact]
    public void Apply_VisitsChildrenInInsertionOrder()
    {
        var groupType = Compile();
        var group = Activator.CreateInstance(groupType)!;
        var add = groupType.GetMethod("Add")!;
        var apply = groupType.GetMethod("Apply")!;
        var handlerType = apply.GetParameters()[0].ParameterType;
        var visited = new List<string>();

        add.Invoke(group, ["background"]);
        add.Invoke(group, ["icons"]);
        apply.Invoke(group, [Handler(handlerType, visited.Add)]);

        Assert.Equal(["background", "icons"], visited);
    }

    [Fact]
    public void Apply_UsesSnapshotAndPropagatesExceptions()
    {
        var groupType = Compile();
        var group = Activator.CreateInstance(groupType)!;
        var add = groupType.GetMethod("Add")!;
        var apply = groupType.GetMethod("Apply")!;
        var handlerType = apply.GetParameters()[0].ParameterType;
        var visited = new List<string>();

        add.Invoke(group, ["first"]);
        add.Invoke(group, ["second"]);
        var exception = Assert.Throws<TargetInvocationException>(() => apply.Invoke(group, [Handler(handlerType, child =>
        {
            visited.Add(child);
            if (child == "first")
                add.Invoke(group, ["third"]);
            if (child == "second")
                throw new InvalidOperationException("stopped");
        })]));

        Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Equal(["first", "second"], visited);
        apply.Invoke(group, [Handler(handlerType, visited.Add)]);
        Assert.Equal(["first", "second", "first", "second", "third"], visited);
    }

    [Fact]
    public void Remove_RemovesOnlyTheFirstMatchingChild()
    {
        var groupType = Compile();
        var group = Activator.CreateInstance(groupType)!;
        var add = groupType.GetMethod("Add")!;
        var remove = groupType.GetMethod("Remove")!;
        var apply = groupType.GetMethod("Apply")!;
        var handlerType = apply.GetParameters()[0].ParameterType;
        var visited = new List<string>();

        add.Invoke(group, ["duplicate"]);
        add.Invoke(group, ["duplicate"]);
        Assert.Equal(true, remove.Invoke(group, ["duplicate"]));
        apply.Invoke(group, [Handler(handlerType, visited.Add)]);

        Assert.Equal(["duplicate"], visited);
    }
}
