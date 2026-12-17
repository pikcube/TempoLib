namespace TempoLib;

/// <summary>
/// Thrown in the very rare instance that the size of __args desyncs with the number of arguments. This should never happen, and I don't have a way to recover if it does.
/// </summary>
public class BusMismatchException(string? message = null) : InvalidOperationException(message ?? DefaultMessage)
{
    private const string DefaultMessage =
        "Somehow the bus is a different length than the parameter where we inject a copy of the bus. " +
        "Something has gone horribly wrong and the moment you needed him most god has forsaken you. " +
        "Best of luck debugging this!";
}