namespace TempoLib;

public interface ITempoReturn
{
    public bool IsContinuation { get; set; }
    public object? ReturnValue { get; }
}