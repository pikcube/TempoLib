using TempoLib;

namespace TempoTestProject;

[Collection("Sequential")]
public class WasRunTests
{
    [Fact]
    public async Task ReadRunOriginalWithoutPrefix()
    {
        Test.Tempo.UnpatchAll();
        Test.Tempo.PatchType(typeof(ReadIfOriginalRanPatch));
        int x = await DummyAsyncMethods.EchoInt(0);
        Assert.Equal(1, x);
        Test.Tempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.EchoInt))]
    public static class ReadIfOriginalRanPatch
    {
        public static int Postfix(bool __runOriginal, int __result)
        {
            return __runOriginal ? 1 : 0;
        }
    }

    [Fact]
    public async Task ReadRunOriginalWithNormalPrefix()
    {
        Test.Tempo.UnpatchAll();
        Test.Tempo.PatchType(typeof(ReadIfOriginalRanAfterCancelPatch));
        int x = await DummyAsyncMethods.EchoInt(1);
        Assert.Equal(0, x);
        Test.Tempo.UnpatchAll();
    }


    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.EchoInt))]
    public static class ReadIfOriginalRanAfterCancelPatch
    {
        public static ITempoReturn Prefix()
        {
            return TempoReturn<int>.Return(1);
        }
        public static int Postfix(bool __runOriginal, int __result)
        {
            return __runOriginal ? 1 : 0;
        }
    }
}