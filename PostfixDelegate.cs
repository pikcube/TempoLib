namespace TempoLib;

internal readonly union PostfixVoidDelegate(TempoVoidPostfix, TempoTaskPostfix);

internal readonly union PostfixValueDelegate<T>(TempoResultPostfix<T>, TempoTaskResultPostfix<T>);

internal delegate void TempoVoidPostfix(object? instance, string[] busNames, object[] busValues);
internal delegate Task TempoTaskPostfix(object? instance, string[] busNames, object[] busValues);
internal delegate T TempoResultPostfix<T>(T result, object? instance, string[] busNames, object[] busValues);
internal delegate Task<T> TempoTaskResultPostfix<T>(T result, object? instance, string[] busNames, object[] busValues);