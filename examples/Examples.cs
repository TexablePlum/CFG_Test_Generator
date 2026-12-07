using System;

namespace Examples;

/// <summary>Przykładowe metody liczbowe do analizy przez generator.</summary>
public static class Numbers
{
    /// <summary>Zwraca znak liczby typu <c>int</c> jako <c>-1</c>, <c>0</c> lub <c>1</c>.</summary>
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

    /// <summary>Zwraca znak liczby typu <c>long</c> jako <c>-1</c>, <c>0</c> lub <c>1</c>.</summary>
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

    /// <summary>Zwraca iloraz całkowity dzielnej i dzielnika.</summary>
    /// <exception cref="ArgumentException">Dzielnik jest równy zero.</exception>
    /// <exception cref="OverflowException">Iloraz <c>int.MinValue</c> i <c>-1</c> przekracza zakres typu <c>int</c>.</exception>
    public static int Divide(int dividend, int divisor)
    {
        if (divisor == 0)
        {
            throw new ArgumentException("The divisor must be nonzero.");
        }

        return dividend / divisor;
    }

    /// <summary>Sprawdza, czy obie wartości są większe od zera.</summary>
    public static bool AreBothPositive(double x, double y)
    {
        if (x > 0 && y > 0)
        {
            return true;
        }

        return false;
    }

    /// <summary>Zlicza cyfry dziesiętne wartości bezwzględnej.</summary>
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
