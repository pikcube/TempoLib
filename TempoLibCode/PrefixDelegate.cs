namespace TempoLib.TempoLibCode;

public readonly union PrefixDelegate(Func<object, Task<ITempoReturn>>, Func<object, Task>);