using System.Reflection;

namespace TempoLib;

internal readonly union PostfixVoidDelegate(TempoVoidPostfix, TempoTaskPostfix);

internal readonly union PostfixValueDelegate<T>(TempoResultPostfix<T>, TempoTaskResultPostfix<T>);

internal delegate void TempoVoidPostfix(object? instance, string[] busNames, object[] busValues, MethodBase original, bool wasOriginalRan);
internal delegate Task TempoTaskPostfix(object? instance, string[] busNames, object[] busValues, MethodBase original, bool wasOriginalRan);
internal delegate T TempoResultPostfix<T>(T result, object? instance, string[] busNames, object[] busValues, MethodBase original, bool wasOriginalRan);
internal delegate Task<T> TempoTaskResultPostfix<T>(T result, object? instance, string[] busNames, object[] busValues, MethodBase original, bool wasOriginalRan);