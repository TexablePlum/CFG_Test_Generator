using System;

namespace Examples;

public static class Numbers
{
    public static int Sign(int x)
    {
        if (x < 0)
        {
            return -1;
        }

        if (x == 0)
        {
            return 0;
        }

        return 1;
    }

    public static int Sign(long x)
    {
        if (x > 0)
        {
            return 1;
        }
        else if (x < 0)
        {
            return -1;
        }

        return 0;
    }

    public static int Divide(int dividend, int divisor)
    {
        if (divisor == 0)
        {
            throw new ArgumentException("The divisor must be nonzero.");
        }

        return dividend / divisor;
    }

    public static bool AreBothPositive(double x, double y)
    {
        if (x > 0 && y > 0)
        {
            return true;
        }

        return false;
    }

    public static int CountDigits(int value)
    {
        int digits = 0;
        do
        {
            value /= 10;
            digits++;
        }
        while (value != 0);

        return digits;
    }
}
