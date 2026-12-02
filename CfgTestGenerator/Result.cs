namespace CfgTestGenerator;

internal sealed record Error(string Message);

internal abstract record Result<T> where T : notnull
{
    private Result()
    {
    }

    private sealed record Success(T Value) : Result<T>;

    public sealed record Failure(string Message) : Result<T>;

    public static implicit operator Result<T>(T value)
    {
        return new Success(value);
    }

    public static implicit operator Result<T>(Error error)
    {
        return new Failure(error.Message);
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
