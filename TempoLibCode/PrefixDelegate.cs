namespace TempoLib.TempoLibCode;

public readonly union PrefixDelegate(Func<object, string[], object[], Task<ITempoReturn>>, Func<object, string[], object[], Task>);