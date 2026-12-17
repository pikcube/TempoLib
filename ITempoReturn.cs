namespace TempoLib;

/// <summary>
/// A type that represents whether the return value of a function should be replaced and what it should be replaced with.
/// </summary>
public interface ITempoReturn
{
    /// <summary>
    /// When true, instructs Tempo to execute the original function and return its result.<br/>
    /// When false, instructs Tempo to not execute the original function and return the value defined in <see cref="ReturnValue"/>.
    /// </summary>
    public bool IsContinuation { get; }

    /// <summary>
    /// When <see cref="IsContinuation"/> is false, this value determines what the function should return if it returns a value. <br/>
    /// When <see cref="IsContinuation"/> is true, this value is assumed to not be meaningfully defined.
    /// </summary>
    public object? ReturnValue { get; }
}