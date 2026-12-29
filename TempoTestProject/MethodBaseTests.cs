using System.Reflection;
using HarmonyLib;
using TempoLib;

namespace TempoTestProject;

[Collection("Sequential")]
[TempoPatch]
public class MethodBaseTests
{
    [Fact]
    public async Task CheckInjectedMethod()
    {
        Test.Tempo.UnpatchAll();
        Test.Tempo.PatchType(typeof(MethodBaseTests));
        await DummyAsyncMethods.EchoInput(typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.EchoInput)));
        Test.Tempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.EchoInput))]
    [TempoAsyncPrefix]
    private static void CheckInput(MethodBase method, MethodBase __originalMethod)
    {
        Assert.Equal(method, __originalMethod);
    }
}