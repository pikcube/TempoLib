using System.Globalization;
using System.Text;
using TempoLib;

namespace TempoTestProject;

[Collection("Sequential")]
public class RefTests
{ 
    [Fact]
    public async Task SimpleAsyncRefMod()
    {
        PostfixTests.TestTempo.UnpatchAll();
        PostfixTests.TestTempo.PatchType(typeof(SimpleAsyncPrefix));
        const string input = "potato";
        string output = await DummyAsyncMethods.SimpleAsyncMethod(input);
        string expectedOutput = input.ToUpperInvariant();
        Assert.Equal(expectedOutput, output);
        PostfixTests.TestTempo.UnpatchAll();
    }


    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.SimpleAsyncMethod))]
    public static class SimpleAsyncPrefix
    {
        [TempoAsyncPrefix]
        public static async Task ModifyInput(TempoRef<string> input)
        {
            StringBuilder output = new();
            foreach (char c in input.Value)
            {
                output.Append(char.ToUpper(c, CultureInfo.InvariantCulture));
            }

            await Task.Yield();
            input.Value = output.ToString();
        }
    }

    [Fact]
    public async Task SyncAsyncRefMod()
    {
        PostfixTests.TestTempo.UnpatchAll();
        PostfixTests.TestTempo.PatchType(typeof(SyncAsyncPatch));
        const string input = "potato";
        string output = await DummyAsyncMethods.SyncAsyncMethod(input);
        string expectedOutput = input.ToUpperInvariant();
        Assert.Equal(expectedOutput, output);
        PostfixTests.TestTempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.SyncAsyncMethod))]
    public static class SyncAsyncPatch
    {
        [TempoAsyncPrefix]
        public static ITempoReturn ModifyInput(ref string input)
        {
            StringBuilder output = new();
            foreach (char c in input)
            {
                output.Append(char.ToUpper(c, CultureInfo.InvariantCulture));
            }

            input = output.ToString();
            return TempoReturn.Continue();
        }
    }

    [Fact]
    public async Task FakeAsyncRefMod()
    {
        PostfixTests.TestTempo.UnpatchAll();
        PostfixTests.TestTempo.PatchType(typeof(TaskReturnPatch));
        const string input = "potato";
        string output = await DummyAsyncMethods.TaskReturningMethod(input);
        string expectedOutput = input.ToUpperInvariant();
        Assert.Equal(expectedOutput, output);
        PostfixTests.TestTempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.TaskReturningMethod))]
    public static class TaskReturnPatch
    {
        [TempoAsyncPrefix]
        public static async Task<ITempoReturn> ModifyInput(TempoRef<string> input)
        {
            StringBuilder output = new();
            foreach (char c in input.Value)
            {
                output.Append(char.ToUpper(c, CultureInfo.InvariantCulture));
                await Task.Yield();
            }

            input.Value = output.ToString();
            return TempoReturn<string>.Return(input.Value);
        }
    }

    [Fact]
    public async Task SimpleModifyTruthRef()
    {
        PostfixTests.TestTempo.UnpatchAll();
        PostfixTests.TestTempo.PatchType(typeof(TruthPatch));
        await DummyAsyncMethods.AssertTruth(false);
        PostfixTests.TestTempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.AssertTruth))]
    public static class TruthPatch
    {
        public static async Task PrefixAsync(TempoRef<bool> isTruth)
        {
            isTruth.Value = true;
            await Task.Yield();
        }
    }

    [Fact]
    public async Task SimpleModifyTruthAfterYeild()
    {
        PostfixTests.TestTempo.UnpatchAll();
        PostfixTests.TestTempo.PatchType(typeof(TruthYieldPatch));
        await DummyAsyncMethods.AssertTruthAfterYield(false);
        PostfixTests.TestTempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.AssertTruthAfterYield))]
    public static class TruthYieldPatch
    {
        public static async Task Prefix(object[] __args)
        {
            __args[0] = true;
            await Task.Yield();
        }
    }

    [Fact]
    public async Task FakeTruthModify()
    {
        PostfixTests.TestTempo.UnpatchAll();
        PostfixTests.TestTempo.PatchType(typeof(FakeTruthModifyPatch));
        await DummyAsyncMethods.AssertTurthInFakeAsync(false);
        PostfixTests.TestTempo.UnpatchAll();
    }

    [TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.AssertTurthInFakeAsync))]
    public static class FakeTruthModifyPatch
    {
        [TempoAsyncPrefix]
        public static void ChangeReality(ref bool isTruth)
        {
            isTruth = true;
        }
    }
}