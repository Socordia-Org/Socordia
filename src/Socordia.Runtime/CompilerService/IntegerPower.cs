namespace Socordia.Core.CompilerService;

// The integer power behind `a ** n`. A float goes through `Math.Pow`, which loses digits above 2^53, so an integer is
// multiplied out by repeated squaring instead. The result wraps around like `*` does, and a negative exponent is an
// error, because its value is not an integer.
public static class IntegerPower
{
    public static int Pow(int value, int exponent)
    {
        if (exponent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(exponent), "An integer power needs a non-negative exponent");
        }

        var result = 1;
        while (exponent > 0)
        {
            if ((exponent & 1) == 1)
            {
                result = unchecked(result * value);
            }

            value = unchecked(value * value);
            exponent >>= 1;
        }

        return result;
    }

    public static long Pow(long value, int exponent)
    {
        if (exponent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(exponent), "An integer power needs a non-negative exponent");
        }

        var result = 1L;
        while (exponent > 0)
        {
            if ((exponent & 1) == 1)
            {
                result = unchecked(result * value);
            }

            value = unchecked(value * value);
            exponent >>= 1;
        }

        return result;
    }
}
