using System.Reflection;

namespace TempoTestProject;

public class DummyAsyncMethods
{
    public static async Task<MethodBase> EchoInput(MethodBase method)
    {
        await Task.Yield();
        return method;
    }

    public static async Task<string> SimpleAsyncMethod(string input)
    {
        await Task.Yield();
        return input;
    }

    public static async Task<string> SyncAsyncMethod(string input)
    {
        return await Task.FromResult(input);
    }

    public static Task<string> TaskReturningMethod(string input)
    {
        return Task.FromResult(input);
    }

    public static async Task AssertTruth(bool isTruth)
    {
        await Task.CompletedTask;
        Assert.True(isTruth);
    }

    public static async Task AssertTruthAfterYield(bool isTruth)
    {
        await Task.Yield();
        Assert.True(isTruth);
    }

    public static Task AssertTurthInFakeAsync(bool isTruth)
    {
        _ = isTruth;
        Assert.True(isTruth);
        return Task.CompletedTask;
    }

    public static async Task<int> EchoInt(int value)
    {
        await Task.Yield();
        return value;
    }

#pragma warning disable CA1822 // Mark members as static
    public async Task InstanceMethodWithoutThis()
#pragma warning restore CA1822 // Mark members as static
    {
        await Task.Yield();
    }
}