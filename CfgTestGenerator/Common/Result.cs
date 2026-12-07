namespace CfgTestGenerator.Common;

/// <summary>Wynik operacji z wariantem sukcesu bez wartości albo z błędem.</summary>
internal abstract record Result
{
    /// <summary>Konstruktor używany przez zagnieżdżone warianty wyniku.</summary>
    private Result()
    {}

    /// <summary>Operacja zakończona sukcesem.</summary>
    public sealed record Success : Result;

    /// <summary>Operacja zakończona błędem.</summary>
    /// <param name="Error">Przyczyna niepowodzenia.</param>
    public sealed record Failure(Error Error) : Result;

    /// <summary>Tworzy wynik niepowodzenia z przekazanego błędu.</summary>
    public static implicit operator Result(Error error)
    {
        return new Failure(error);
    }
}

/// <summary>Wynik operacji z wartością w przypadku sukcesu albo z błędem.</summary>
/// <typeparam name="T">Typ zwracanej wartości.</typeparam>
internal abstract record Result<T> where T : notnull
{
    /// <summary>Konstruktor używany przez zagnieżdżone warianty wyniku.</summary>
    private Result()
    {}

    /// <summary>Operacja zakończona sukcesem z wartością.</summary>
    /// <param name="Value">Wartość zwrócona przez operację.</param>
    private sealed record Success(T Value) : Result<T>;

    /// <summary>Operacja zakończona błędem.</summary>
    /// <param name="Error">Przyczyna niepowodzenia.</param>
    public sealed record Failure(Error Error) : Result<T>;

    /// <summary>Tworzy wynik sukcesu z przekazanej wartości.</summary>
    public static implicit operator Result<T>(T value)
    {
        return new Success(value);
    }

    /// <summary>Tworzy wynik niepowodzenia z przekazanego błędu.</summary>
    public static implicit operator Result<T>(Error error)
    {
        return new Failure(error);
    }

    /// <summary>Pobiera wartość z wyniku sukcesu.</summary>
    /// <exception cref="InvalidOperationException">Wynik zawiera błąd.</exception>
    public static explicit operator T(Result<T> result)
    {
        if (result is Success success)
        {
            return success.Value;
        }

        throw new InvalidOperationException("A failed result has no value.");
    }
}
