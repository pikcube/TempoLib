namespace TempoLib;

public class BusMismatchException(string? message = null) : InvalidOperationException(message ?? DefaultMessage)
{
    private const string DefaultMessage =
        "Somehow the bus is a different length than the parameter where we inject a copy of the bus. " +
        "Something has gone horribly wrong and the moment you needed him most god has forsaken you. " +
        "Best of luck debugging this!";
}