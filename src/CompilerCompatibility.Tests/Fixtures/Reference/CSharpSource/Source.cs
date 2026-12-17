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
}
