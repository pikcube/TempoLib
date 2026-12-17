namespace TempoLib;

/// <inheritdoc />
public class TempoReturn : ITempoReturn
{
    /// <inheritdoc />
    public bool IsContinuation { get; set; }

    /// <summary>
    /// This value is always null since we are not wrapping a return value.
    /// </summary>
    public object? ReturnValue => null;

    /// <summary>
    /// Create a tempo return that tells tempo to execute the original function.
    /// </summary>
    /// <returns>A tempo return representing a continuation</returns>
    public static TempoReturn Continue()
    {
        return new TempoReturn(true);
    }

    /// <summary>
    /// Create a tempo return that tells tempo to return early.
    /// </summary>
    /// <returns>A tempo return that tells tempo to return early.</returns>
    public static TempoReturn Return()
    {
        return new TempoReturn(false);
    }

    private TempoReturn(bool isContinuation)
    {
        IsContinuation = isContinuation;
    }

    internal static TempoReturn FromITempoReturn(ITempoReturn iTempoReturn)
    {
        if (iTempoReturn is TempoReturn t)
        {
            return t;
        }

        return new TempoReturn(iTempoReturn.IsContinuation);
    }
}

/// <inheritdoc />
public class TempoReturn<T> : ITempoReturn
{
    /// <inheritdoc />
    public bool IsContinuation { get; set; }

    /// <inheritdoc />
    public object? ReturnValue => Value;

    /// <summary>
    /// When <see cref="IsContinuation"/> is false, this value determines what the function should return if it returns a value. <br/>
    /// When <see cref="IsContinuation"/> is true, this value is assumed to not be meaningfully defined.
    /// </summary>
    public T? Value { get; set; }

    /// <summary>
    /// Create a tempo return that tells tempo to execute the original function.
    /// </summary>
    /// <returns>A tempo return representing a continuation</returns>
    public static TempoReturn<T> Continue()
    {
        return new TempoReturn<T>(true);
    }

    /// <summary>
    /// Create a tempo return that tells Tempo to return early with the return value provided.
    /// </summary>
    /// <param name="value">The value to return.</param>
    /// <returns>A tempo return representing an early return wrapping the new return value.</returns>
    public static TempoReturn<T> Return(T value)
    {
        return new TempoReturn<T>(false, value);
    }

    private TempoReturn(bool isContinuation, T? value = default)
    {
        IsContinuation = isContinuation;
        Value = value;
    }

    internal static TempoReturn<T> FromITempoReturn(ITempoReturn iTempoReturn)
    {
        if (iTempoReturn is TempoReturn<T> t)
        {
            return t;
        }

        if (iTempoReturn.IsContinuation)
        {
            return new TempoReturn<T>(iTempoReturn.IsContinuation);
        }

        if (iTempoReturn.ReturnValue is not null && iTempoReturn.ReturnValue is not T)
        {
            throw new InvalidCastException("Return value is the wrong type.");
        }

        return new TempoReturn<T>(iTempoReturn.IsContinuation, (T?)iTempoReturn.ReturnValue);
    }
}