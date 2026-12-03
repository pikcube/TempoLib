namespace TempoLib.TempoLibCode;

public class TempoReturn : ITempoReturn
{
    public bool IsContinuation { get; set; }
    public object? ReturnValue => null;

    public static TempoReturn Continue()
    {
        return new TempoReturn(true);
    }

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

public class TempoReturn<T> : ITempoReturn
{
    public bool IsContinuation { get; set; }
    public object? ReturnValue => Value;
    public T? Value { get; set; }

    public static TempoReturn<T> Continue()
    {
        return new TempoReturn<T>(true);
    }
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