namespace TempoLib;

internal class ParameterBus
{
    internal object? Instance { get; init; }
    internal required object[] Args { get; init; }
}