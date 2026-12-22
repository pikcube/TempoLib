using TempoLib;

namespace TempoTestProject;

[Collection("Sequential")]
public class InjectionTests
{
    [Fact]
    public async Task GetInstanceWhenNotReferenced()
    {
        PostfixTests.TestTempo.UnpatchAll();
        PostfixTests.TestTempo.PatchType(typeof(InjectInstancePatch));
        await new DummyAsyncMethods().InstanceMethodWithoutThis();
        PostfixTests.TestTempo.UnpatchAll();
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