namespace CfgTestGenerator.Common;

internal abstract record Result
{
    private Result()
    {}

    public sealed record Success : Result;

    public sealed record Failure(Error Error) : Result;

    public static implicit operator Result(Error error)
    {
        return new Failure(error);
    }
}

internal abstract record Result<T> where T : notnull
{
    private Result()
    {}

    private sealed record Success(T Value) : Result<T>;

    public sealed record Failure(Error Error) : Result<T>;

    public static implicit operator Result<T>(T value)
    {
        return new Success(value);
    }

    public static implicit operator Result<T>(Error error)
    {
        return new Failure(error);
    }

    public static explicit operator T(Result<T> result)
    {
        if (result is Success success)
        {
            return success.Value;
        }

        throw new InvalidOperationException("A failed result has no value.");
    }
}
