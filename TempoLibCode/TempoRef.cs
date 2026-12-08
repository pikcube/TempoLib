namespace TempoLib.TempoLibCode;

public class TempoRef<T>(T value) : ITempoRef
{
    public T Value { get; set; } = value;
    public object? CurrentValue => Value;
}

public interface ITempoRef
{
    public object? CurrentValue { get; }
}