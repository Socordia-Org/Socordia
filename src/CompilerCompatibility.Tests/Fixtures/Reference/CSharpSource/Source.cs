namespace CSharpSource;

public delegate void Tick(int value);

public class Source
{
    public event Tick Ticked;

    public void Fire(int value)
    {
        Ticked?.Invoke(value);
    }

    public int Add(int a, int b)
    {
        return a + b;
    }

    // Filled by the caller with the source text of the argument, as the .NET convention does.
    public string Describe(int value, [System.Runtime.CompilerServices.CallerArgumentExpression("value")] string expression = "")
    {
        return expression;
    }

    public int Sub(int a, int b)
    {
        return a - b;
    }

    public int Mul(int a, int b)
    {
        return a * b;
    }

    public int Identity(int a)
    {
        return a;
    }

    public int Max(int a, int b)
    {
        if (a > b)
        {
            return a;
        }

        return b;
    }

    public int Sum(int n)
    {
        int total = 0;
        int i = 1;
        while (i <= n)
        {
            total = total + i;
            i = i + 1;
        }

        return total;
    }

    public int Optional(int a, int b = 7)
    {
        return a + b;
    }

    public static T ZeroOf<T>() where T : IZero<T>
    {
        return T.Zero();
    }
}

public interface IZero<T>
{
    static abstract T Zero();
}

public sealed class CSharpZero : IZero<CSharpZero>
{
    public static CSharpZero Zero()
    {
        return new CSharpZero();
    }
}
