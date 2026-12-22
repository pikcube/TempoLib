using TempoLib;

namespace TempoTestProject;

[Collection("Sequential")]
public class PriorityTest
{
    [Theory]
    [InlineData(typeof(PriorityPatch400), typeof(PriorityPatch400), typeof(PriorityPatch800), typeof(PriorityPatch800))]
    [InlineData(typeof(PriorityPatch800), typeof(PriorityPatch400), typeof(PriorityPatch400), typeof(PriorityPatch800))]
    [InlineData(typeof(PriorityPatch800), typeof(PriorityPatch800), typeof(PriorityPatch800), typeof(PriorityPatch800))]
    [InlineData(typeof(PriorityPatch400), typeof(PriorityPatch400), typeof(PriorityPatch800), typeof(PriorityPatch400))]
    [InlineData(typeof(PriorityPatch400), typeof(PriorityPatch400), typeof(PriorityPatch800), typeof(PriorityPatch800), 
        typeof(PriorityPatch400), typeof(PriorityPatch400), typeof(PriorityPatch800), typeof(PriorityPatch800))]
    public async Task TestingPatchPriority(params Type[] types)
    {
        PostfixTests.TestTempo.UnpatchAll();
        foreach (Type type in types)
        {
            PostfixTests.TestTempo.PatchType(type);
        }
        await DummyAsyncMethods.EchoInt(int.MaxValue);
        PostfixTests.TestTempo.UnpatchAll();
    }

    [TempoPriority(800)]
    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.EchoInt))]
    public static class PriorityPatch800
    {
        public static void Prefix(ref int value)
        {
            Assert.True(value >= 800);
            value = 800;
        }
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.EchoInt))]
    public static class PriorityPatch400
    {
        public static void Prefix(ref int value)
        {
            Assert.True(value >= 400);
            value = 400;
        }
    }
}