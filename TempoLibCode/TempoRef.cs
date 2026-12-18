namespace TempoLib;

/// <inheritdoc />
public class TempoRef<T>(T value) : ITempoRef
{
    /// <summary>
    /// The strongly typed current value of the parameter.
    /// </summary>
    public T Value { get; set; } = value;

    /// <inheritdoc />
    public object? CurrentValue => Value;
}

/// <summary>
/// A wrapper allowing for modification of parameters by reference.
/// </summary>
public interface ITempoRef
{
    /// <summary>
    /// The current value of the parameter.
    /// </summary>
    public object? CurrentValue { get; }
}