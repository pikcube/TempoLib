using HarmonyLib;
using TempoLib;

namespace TempoTestProject;

[Collection("Sequential")]
public class PostfixTests
{
    [Fact]
    public async Task PostfixRunsTest()
    {
        TempoPatchInfo.NeverCallThisOutsideOfTests_ResetTempo();
        Tempo.PatchType(typeof(ThrowThePotatoPatch));
        await Assert.ThrowsAsync<PotatoException>(async() => await DummyAsyncMethods.SimpleAsyncMethod("potato"));
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.SimpleAsyncMethod))]
    public static class ThrowThePotatoPatch
    {
        [TempoAsyncPostfix]
        public static async Task ThrowAsync(string __result)
        {
            if (__result == "potato")
            {
                throw new PotatoException("It's a potato");
            }

            await Task.Yield();
        }
    }

    [Fact]
    public async Task PostfixTheTruthTest()
    {
        TempoPatchInfo.NeverCallThisOutsideOfTests_ResetTempo();
        Tempo.PatchType(typeof(ThrowPotatoAfterTruthPatch));
        await Assert.ThrowsAsync<PotatoException>(async() => await DummyAsyncMethods.AssertTruthAfterYield(true));
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.AssertTruthAfterYield))]
    public static class ThrowPotatoAfterTruthPatch
    {
        public static async Task PostfixAsync(bool isTruth)
        {
            await Task.Yield();
            if (isTruth)
            {
                throw new PotatoException("The truth has revealed potatoes!");
            }
        }
    }

    [Fact]
    public async Task SuperPatchTest()
    {
        TempoPatchInfo.NeverCallThisOutsideOfTests_ResetTempo();
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        Tempo.Patch(new TempoPatchInfo(
            typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.SimpleAsyncMethod)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Prefix)),
            typeof(SuperPatch).DeclaredMethod(nameof(SuperPatch.Postfix))
        ));
        string result = await DummyAsyncMethods.SimpleAsyncMethod("potato");
        Assert.Equal("potato", result);
    }

    public static class SuperPatch
    {
        public static async Task Prefix()
        {
            await Task.Yield();
        }

        public static async Task Postfix()
        {
            await Task.Yield();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100000)]
    [InlineData(200000)]
    [InlineData(300000)]
    [InlineData(400000)]
    [InlineData(500000)]
    [InlineData(600000)]
    [InlineData(700000)]
    [InlineData(800000)]
    [InlineData(900000)]
    public async Task VerifyMethodCountForPassthroughs(int patchCount)
    {
        TempoPatchInfo.NeverCallThisOutsideOfTests_ResetTempo();
        for (int n = 0; n < patchCount; ++n)
        {
            Tempo.Patch(new TempoPatchInfo(
                typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.EchoInt)),
                typeof(CounterPatch).DeclaredMethod(nameof(CounterPatch.Prefix)),
                typeof(CounterPatch).DeclaredMethod(nameof(CounterPatch.Postfix))
            ));
        }

        int result = await DummyAsyncMethods.EchoInt(0);
        Assert.Equal(2 * patchCount, result);
    }

    public static class CounterPatch
    {
        public static async Task Prefix(TempoRef<int> value)
        {
            ++value.Value;
            await Task.Yield();
        }

        public static async Task<int> Postfix(int __result)
        {
            await Task.Yield();
            return __result + 1;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100000)]
    [InlineData(200000)]
    [InlineData(300000)]
    [InlineData(400000)]
    [InlineData(500000)]
    [InlineData(600000)]
    [InlineData(700000)]
    [InlineData(800000)]
    [InlineData(900000)]
    public async Task VerifyMethodCountForTempoReturn(int patchCount)
    {
        TempoPatchInfo.NeverCallThisOutsideOfTests_ResetTempo();
        for (int n = 0; n < patchCount; ++n)
        {
            Tempo.Patch(new TempoPatchInfo(
                typeof(DummyAsyncMethods).DeclaredMethod(nameof(DummyAsyncMethods.EchoInt)),
                typeof(CounterReturnPatch).DeclaredMethod(nameof(CounterReturnPatch.Prefix)),
                typeof(CounterReturnPatch).DeclaredMethod(nameof(CounterReturnPatch.Postfix))
            ));
        }

        int result = await DummyAsyncMethods.EchoInt(0);
        if (patchCount == 0)
        {
            Assert.Equal(0, result);
        }
        else
        {
            Assert.Equal(1 + patchCount, result);
        }
    }

    public static class CounterReturnPatch
    {
        public static async Task<ITempoReturn> Prefix(TempoRef<int> value)
        {
            ++value.Value;
            await Task.Yield();
            return TempoReturn<int>.Return(value.Value);
        }

        public static async Task<int> Postfix(int __result)
        {
            await Task.Yield();
            return __result + 1;
        }
    }

}