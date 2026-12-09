namespace TempoLib.TempoLibCode;

public readonly union PostfixVoidDelegate(TempoVoidPostfix, TempoTaskPostfix);

public readonly union PostfixValueDelegate<T>(TempoResultPostfix<T>, TempoTaskResultPostfix<T>);

public delegate void TempoVoidPostfix(object? instance, string[] busNames, object[] busValues);
public delegate Task TempoTaskPostfix(object? instance, string[] busNames, object[] busValues);
public delegate T TempoResultPostfix<T>(T result, object? instance, string[] busNames, object[] busValues);
public delegate Task<T> TempoTaskResultPostfix<T>(T result, object? instance, string[] busNames, object[] busValues);