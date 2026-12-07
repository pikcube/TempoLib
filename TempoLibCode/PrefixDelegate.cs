namespace TempoLib.TempoLibCode;

public readonly union PrefixDelegate<T>(
    Action<T, string[], object[]>,
    Func<T, string[], object[], ITempoReturn>,
    Func<T, string[], object[], Task>,
    Func<T, string[], object[], Task<ITempoReturn>>
    );