using TempoLib;

namespace TempoTestProject;

[Collection("Sequential")]
public class InjectionTests
{
    [Fact]
    public async Task GetInstanceWhenNotReferenced()
    {
        Test.Tempo.UnpatchAll();
        Test.Tempo.PatchType(typeof(InjectInstancePatch));
        await new DummyAsyncMethods().InstanceMethodWithoutThis();
        Test.Tempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.InstanceMethodWithoutThis))]
    public static class InjectInstancePatch
    {
        public static async Task PrefixAsync(DummyAsyncMethods __instance)
        {
            Assert.NotNull(__instance);
            await Task.Yield();
        }
    }
}