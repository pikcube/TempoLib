using System.Reflection;

namespace TempoLib;

internal readonly union PrefixDelegate(
    TempoVoidPrefix,
    TempoReturnPrefix,
    TempoTaskPrefixAsync,
    TempoTaskReturnPrefixAsync
    );

internal delegate void TempoVoidPrefix(object? instance, string[] busNames, object?[] busValues, MethodBase original, bool willOriginalRun);
internal delegate ITempoReturn TempoReturnPrefix(object? instance, string[] busNames, object?[] busValues, MethodBase original, bool willOriginalRun);
internal delegate Task TempoTaskPrefixAsync(object? instance, string[] busNames, object?[] busValues, MethodBase original, bool willOriginalRun);
internal delegate Task<ITempoReturn> TempoTaskReturnPrefixAsync(object? instance, string[] busNames, object?[] busValues, MethodBase original, bool willOriginalRun);