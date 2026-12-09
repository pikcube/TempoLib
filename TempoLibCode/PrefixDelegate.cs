namespace TempoLib.TempoLibCode;

public readonly union PrefixDelegate(
    TempoVoidPrefix,
    TempoReturnPrefix,
    TempoTaskPrefixAsync,
    TempoTaskReturnPrefixAsync
    );

public delegate void TempoVoidPrefix(object? instance, string[] busNames, object[] busValues);
public delegate ITempoReturn TempoReturnPrefix(object? instance, string[] busNames, object[] busValues);
public delegate Task TempoTaskPrefixAsync(object? instance, string[] busNames, object[] busValues);
public delegate Task<ITempoReturn> TempoTaskReturnPrefixAsync(object? instance, string[] busNames, object[] busValues);