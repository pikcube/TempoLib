using HarmonyLib;
using System.Data;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace TempoLib.TempoLibCode;

public class TempoPatchInfo
{ 
    public TempoPatchInfo(MethodInfo targetMethod, MethodInfo? prefix = null, MethodInfo? postfix = null, int priority = Priority.Normal)
    {
        TargetMethod = targetMethod;
        Prefix = prefix;
        Postfix = postfix;
        TempoPatchPriority = priority;
        _ = ReservedTempoState9;
        _ = ReservedTempoState8;
        _ = ExecutingTempoPrefixesState;
        _ = ReservedTempoState6;
        _ = ReservedTempoState5;
    }

    private const int ReservedTempoState9 = -9;
    private const int ReservedTempoState8 = -8;
    private const int ExecutingTempoPrefixesState = -7;
    private const int ReservedTempoState6 = -6;
    private const int ReservedTempoState5 = -5;

    private MethodInfo TargetMethod { get; }
    private MethodInfo? Prefix { get; }
    private MethodInfo? Postfix { get; }
    private int TempoPatchPriority { get; }
    private delegate void ValueRefWriter<TState>(ref TState asyncStateMachine, FieldInfo field, object value);
    private static Dictionary<MethodInfo, List<TempoPatchInfo>> PrefixMethods { get; } = [];
    private static Dictionary<MethodInfo, List<TempoPatchInfo>> PostfixMethods { get; } = [];
    private static Dictionary<int, TaskAwaiter<(ITempoReturn, object[])>> TempoPrefixAwaiter { get; } = [];
    private static Dictionary<MethodInfo, string[]> ParameterBusSchedule { get; } = [];
    private static Dictionary<MethodInfo, object[]> ParameterBusStation { get; } = [];
    public static Dictionary<Type, MethodInfo> TargetMethodLookup { get; } = [];

    public void Patch()
    {
        if (Prefix is not null)
        {
            PatchPrefix();
        }

        if (Postfix is not null)
        {
            PatchPostfix();
        }
    }

    public void Unpatch()
    {
        if (Prefix is not null && PrefixMethods.TryGetValue(TargetMethod, out List<TempoPatchInfo>? prefixValues))
        {
            prefixValues.Remove(this);
        }

        if (Postfix is not null && PostfixMethods.TryGetValue(TargetMethod, out List<TempoPatchInfo>? postfixValues))
        {
            postfixValues.Remove(this);
        }
    }

    private void PatchPrefix()
    {
        CreateHarmonyPrefixPatchIfNecessary();
        TestArguments(Prefix!.GetParameters(), ParameterBusSchedule[TargetMethod], false);
        PrefixMethods[TargetMethod].Add(this);
    }

    private void PatchPostfix()
    {
        CreateHarmonyPostfixPatchIfNecessary();
        TestArguments(Postfix!.GetParameters(), ParameterBusSchedule[TargetMethod], TargetMethod.ReturnType.GenericTypeArguments.Length != 0);
        PostfixMethods[TargetMethod].Add(this);
    }

    private void CreateHarmonyPrefixPatchIfNecessary()
    {
        if (PrefixMethods.ContainsKey(TargetMethod))
        {
            return;
        }

        PrefixMethods[TargetMethod] = [];

        ParameterBusSchedule[TargetMethod] = [.. TargetMethod.GetParameters().Select(pi => pi.Name ?? string.Empty)];

        if (TargetMethod.HasStateMachine())
        {
            CreateHarmonyStateMachinePrefix();
        }
        else
        {
            CreateHarmonyTaskReplacerPatch();
        }
    }

    private void CreateHarmonyTaskReplacerPatch()
    {
        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo prefixMethod = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixBulldozerVoid));
            Tempo.TempoHarmony.Patch(TargetMethod, new HarmonyMethod(prefixMethod, priority: Priority.Last));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixBulldozerValue)).MakeGenericMethod(generics.Single());
            Tempo.TempoHarmony.Patch(TargetMethod, new HarmonyMethod(method, priority: Priority.Last));
        }
    }

    private void CreateHarmonyStateMachinePrefix()
    {
        Type stateMachineType = TargetMethod.StateMachineType();

        if (IsParameterBusRequired(TargetMethod, stateMachineType))
        {
            Tempo.TempoHarmony.Patch(TargetMethod, new HarmonyMethod(BusParametersForAsyncPrefix, priority: Priority.Last));
        }

        TargetMethodLookup[stateMachineType] = TargetMethod;


        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo prefixMethod = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixWrapperVoid)).MakeGenericMethod(stateMachineType);
            Tempo.TempoHarmony.Patch(stateMachineType.DeclaredMethod("MoveNext"), new HarmonyMethod(prefixMethod, priority: Priority.First));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixWrapperValue))
                .MakeGenericMethod(stateMachineType, generics.Single());

            Tempo.TempoHarmony.Patch(stateMachineType.DeclaredMethod("MoveNext"), new HarmonyMethod(method, priority: Priority.First));
        }
    }

    private void CreateHarmonyPostfixPatchIfNecessary()
    {
        if (PostfixMethods.ContainsKey(TargetMethod))
        {
            return;
        }

        PostfixMethods[TargetMethod] = [];

        ParameterBusSchedule[TargetMethod] = [.. TargetMethod.GetParameters().Select(pi => pi.Name ?? string.Empty)];

        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPostfixWrapperVoid));
            Tempo.TempoHarmony.Patch(TargetMethod, postfix: new HarmonyMethod(method, priority: Priority.First));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPostfixWrapperValue))
                .MakeGenericMethod(generics.Single());

            Tempo.TempoHarmony.Patch(TargetMethod, postfix: new HarmonyMethod(method, priority: Priority.First));
        }
    }

    private static void TestArguments(ParameterInfo[] parameters, string[] busNames, bool isPostfixWithReturn)
    {
        foreach (string patchParameterName in parameters.Select(pi => pi.Name ?? ""))
        {
            switch (patchParameterName)
            {
                case "__result" when !isPostfixWithReturn:
                    throw new Exception("Can't inject the result into a postfix without a return value");
                case "__instance":
                case "__args":
                case "__result":
                    continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);

            if (indexOnBus != -1)
            {
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }
        }
    }

    private PrefixDelegate GeneratePrefixDelegate()
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        if (Prefix.ReturnType == typeof(void))
        {
            return (TempoVoidPrefix)GenerateMappedPrefixDelegate;
        }

        if (Prefix.ReturnType.IsAssignableTo(typeof(ITempoReturn)))
        {
            return (TempoReturnPrefix)GenerateMappedPrefixDelegate<ITempoReturn>;
        }

        if (Prefix.ReturnType.IsGenericType && Prefix.ReturnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type taskGenericParameter = Prefix.ReturnType.GenericTypeArguments.SingleOrDefault() ?? throw new Exception("Prefix must return void, ITempoReturn, Task, or Task<ITempoReturn>");
            if (taskGenericParameter == typeof(ITempoReturn) || taskGenericParameter.IsAssignableTo(typeof(ITempoReturn)))
            {
                return (TempoTaskReturnPrefixAsync)GenerateMappedPrefixDelegate<Task<ITempoReturn>>;
            }

            throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
        }

        if (Prefix.ReturnType == typeof(Task))
        {
            return (TempoTaskPrefixAsync)GenerateMappedPrefixDelegate<Task>;
        }

        throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
    }

    private PostfixVoidDelegate GeneratePostfixVoidDelegate()
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        if (Postfix.ReturnType == typeof(void))
        {
            return (TempoVoidPostfix)GenerateMappedPostfixDelegate;
        }
        
        if (Postfix.ReturnType == typeof(Task))
        {
            return (TempoTaskPostfix)GenerateTaskMappedPostfixDelegate;
        }

        throw new Exception("Postfix must return void or a Task");
    }

    private PostfixValueDelegate<TResult> GeneratePostfixValueDelegate<TResult>()
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        if (Postfix.ReturnType == typeof(void) || Postfix.ReturnType.IsAssignableTo(typeof(TResult)))
        {
            return (TempoResultPostfix<TResult>)GenerateResultMappedPostfixDelegate;
        }

        if (Postfix.ReturnType == typeof(Task<TResult>) || Postfix.ReturnType == typeof(Task))
        {
            return (TempoTaskResultPostfix<TResult>)GenerateTaskResultMappedPostfixDelegate;
        }

        throw new Exception("Postfix must return void, T, Task, or Task<T>");
    }

    private void GenerateMappedPostfixDelegate(object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix(busNames, busValues, instance, Postfix.GetParameters())
        ];

        Postfix.Invoke(null, arguments);
    }

    private Task GenerateTaskMappedPostfixDelegate(object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix(busNames, busValues, instance, Postfix.GetParameters())
        ];

        return (Task)Postfix.Invoke(null, arguments)!;
    }

    private TResult GenerateResultMappedPostfixDelegate<TResult>(TResult result, object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix(result, busNames, busValues, instance, Postfix.GetParameters())
        ];

        if (Postfix.ReturnType == typeof(void))
        {
            Postfix.Invoke(null, arguments);
            result = GetResult(Postfix.GetParameters(), arguments, result);
        }
        else
        {
            result = (TResult)Postfix.Invoke(null, arguments)!;
        }

        return result;
    }

    private async Task<TResult> GenerateTaskResultMappedPostfixDelegate<TResult>(TResult result, object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix(result, busNames, busValues, instance, Postfix.GetParameters())
        ];

        if (Postfix.ReturnType == typeof(Task))
        {
            await (Task)Postfix.Invoke(null, arguments)!;
            result = GetResult(Postfix.GetParameters(), arguments, result);
        }
        else
        {
            result = await (Task<TResult>)Postfix.Invoke(null, arguments)!;
        }

        return result;
    }

    private List<object?> GenerateArgumentsForPostfix(string[] busNames, object[] busValues, object? instance, ParameterInfo[] parameters)
    {
        return GenerateArgumentsForPostfix<object>(null!, busNames, busValues, instance, parameters, true);
    }

    private List<object?> GenerateArgumentsForPostfix<T>(T result, string[] busNames, object[] busValues, object? instance, ParameterInfo[] parameters, bool isVoid = false)
    {
        List<object?> arguments = [];
        foreach (ParameterInfo pi in parameters)
        {
            string patchParameterName = pi.Name ?? string.Empty;
            switch (patchParameterName)
            {
                case "__args":
                    arguments.Add(GenerateArgumentsForPostfix(result, busNames, busValues, instance, TargetMethod.GetParameters(), isVoid).Cast<object>().ToArray());
                    continue;
                case "__instance":
                    arguments.Add(instance);
                    continue;
                case "__result" when isVoid:
                    throw new InvalidOperationException();
                case "__result" when pi.ParameterType == typeof(TempoRef<T>):
                    arguments.Add(new TempoRef<T>(result));
                    continue;
                case "__result":
                    arguments.Add(result);
                    continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);

            if (indexOnBus != -1)
            {
                if (pi.ParameterType.IsAssignableTo(typeof(ITempoRef)))
                {
                    arguments.Add(typeof(TempoRef<>)
                        .MakeGenericType(pi.ParameterType.GenericTypeArguments)
                        .DeclaredConstructor(pi.ParameterType.GenericTypeArguments)
                        .Invoke([busValues[indexOnBus]]));
                }
                else
                {
                    arguments.Add(busValues[indexOnBus]);
                }
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }

            arguments.Add(AccessTools.DeclaredField(TargetMethod.DeclaringType, nameOnBus[3..]).GetValue(instance));
        }

        return arguments;
    }

    private static TResult GetResult<TResult>(ParameterInfo[] parameters, object?[] arguments, TResult result)
    {
        foreach ((object? value, ParameterInfo parameter) in arguments.Zip(parameters))
        {
            if (parameter.ParameterType.IsByRef && parameter.Name == "__result")
            {
                result = (TResult)value!;
            }
            else if (value is TempoRef<TResult> tr && parameter.Name == "__result")
            {
                result = tr.Value;
            }
        }

        return result;
    }

    private void GenerateMappedPrefixDelegate(object? instance, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPrefix(busNames, busValues, instance, Prefix.GetParameters())
        ];

        Prefix.Invoke(null, arguments);
        WriteBackRefs(Prefix.GetParameters(), arguments, busNames, busValues);
    }

    private T GenerateMappedPrefixDelegate<T>(object? instance, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments = [.. GenerateArgumentsForPrefix(busNames, busValues, instance, Prefix.GetParameters())];

        object result = Prefix.Invoke(null, arguments) ?? throw new NoNullAllowedException("Method must return a valid type");

        WriteBackRefs(Prefix.GetParameters(), arguments, busNames, busValues);
        
        if (result is T t)
        {
            return t;
        }
        
        return (T)AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(Reboxxer))
            .MakeGenericMethod(result.GetType().GenericTypeArguments)
            .Invoke(null, [result])!;
    }

    private List<object?> GenerateArgumentsForPrefix(string[] busNames, object[] busValues, object? instance, ParameterInfo[] parameters)
    {
        List<object?> arguments = [];
        foreach (ParameterInfo pi in parameters)
        {
            string patchParameterName = pi.Name ?? string.Empty;
            switch (patchParameterName)
            {
                case "__args":
                    arguments.Add(GenerateArgumentsForPrefix(busNames, busValues, instance, TargetMethod.GetParameters()).Cast<object>().ToArray());
                    continue;
                case "__instance":
                    arguments.Add(instance);
                    continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);
            
            if (indexOnBus != -1)
            {
                if (pi.ParameterType.IsAssignableTo(typeof(ITempoRef)))
                { 
                    arguments.Add(typeof(TempoRef<>)
                        .MakeGenericType(pi.ParameterType.GenericTypeArguments)
                        .DeclaredConstructor(pi.ParameterType.GenericTypeArguments)
                        .Invoke([busValues[indexOnBus]]));
                }
                else
                {
                    arguments.Add(busValues[indexOnBus]);
                }
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }

            arguments.Add(AccessTools.DeclaredField(TargetMethod.DeclaringType, nameOnBus[3..]).GetValue(instance));
        }

        return arguments;
    }

    private static async Task<ITempoReturn> Reboxxer<T>(Task<T> result) where T : ITempoReturn => await result;

    private static void WriteBackRefs(ParameterInfo[] prefixParams, object?[] arguments, string[] busNames, object[] busValues)
    {
        foreach ((object? value, ParameterInfo parameter) in arguments.Zip(prefixParams))
        {
            if (parameter.ParameterType.IsByRef)
            {
                GetParameterInfo(parameter.Name!, busNames, out int indexOnBus, out string _);
                busValues[indexOnBus] = value!;
            }
            else if (value is ITempoRef tr)
            {
                GetParameterInfo(parameter.Name!, busNames, out int indexOnBus, out string _);
                busValues[indexOnBus] = tr.CurrentValue!;
            }
        }
    }

    private static void GetParameterInfo(string patchParameterName, string[] busNames, out int busIndex, out string busName)
    {
        if (TryGetIndexFromInjection(patchParameterName, out busIndex))
        {
            busName = busNames[busIndex];
            return;
        }

        busName = patchParameterName;
        busIndex = busNames.IndexOf(patchParameterName);
    }

    private static bool TryGetIndexFromInjection(string input, out int value)
    {
        value = -1;
        return input.Length >= 3 && input[..2] == "__" && int.TryParse(input[2..], out value);
    }

    private static object[] CallBusIfRequired<T>(string[] names, ref T asyncStateMachine, MethodInfo originalMethod) where T : IAsyncStateMachine
    {
        if (ParameterBusStation.Remove(originalMethod, out object[]? bus))
        {
            return bus;
        }

        object[] vals = new object[names.Length];

        for (int n = 0; n < names.Length; ++n)
        {
            vals[n] = AccessTools.DeclaredField(typeof(T), names[n]).GetValue(asyncStateMachine)!;
        }

        return vals;
    }

    private static void BusParametersForAsyncPrefix(MethodInfo __originalMethod, object[] __args)
    {
        ParameterBusStation[__originalMethod] = __args;
    }

    private static bool IsParameterBusRequired(MethodInfo targetMethod, Type stateMachineType)
    {
        List<string> fieldNames = stateMachineType.GetFieldNames();
        foreach (ParameterInfo pi in targetMethod.GetParameters())
        {
            if (pi.Name is null)
            {
                continue;
            }
            if (fieldNames.Contains(pi.Name))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool TempoPrefixBulldozerVoid(ref Task __result, MethodInfo __originalMethod, object __instance, object[] __args)
    {
        __result = TempoReplacement(__originalMethod, __instance, __args);
        return false;
    }
    private static bool TempoPrefixBulldozerValue<T>(ref Task<T> __result, MethodInfo __originalMethod, object __instance, object[] __args)
    {
        __result = TempoReplacement<T>(__originalMethod, __instance, __args);
        return false;
    }

    private static async Task TempoReplacement(MethodInfo __originalMethod, object __instance, object[] __args)
    {
        (ITempoReturn result, object[] _) = await TempoPrefixWrapperAsync(__instance, ParameterBusSchedule[__originalMethod], __args, TempoReturn.Continue(), __originalMethod);

        if (!result.IsContinuation)
        {
            return;
        }

        MethodInfo stubMatchingOriginal = GetMatchingStubToPatch(__originalMethod);
        HarmonyMethod harmonyStandin = new(stubMatchingOriginal)
        {
            reversePatchType = HarmonyReversePatchType.Snapshot
        };
        MethodInfo target = Harmony.ReversePatch(__originalMethod, harmonyStandin);
        await (Task)target.Invoke(null, [__instance, ..__args])!;
    }

    private static async Task<T> TempoReplacement<T>(MethodInfo __originalMethod, object __instance, object[] __args)
    {
        (ITempoReturn result, object[] _) = await TempoPrefixWrapperAsync(__instance, ParameterBusSchedule[__originalMethod], __args, TempoReturn<T>.Continue(), __originalMethod);

        if (!result.IsContinuation)
        {
            return TempoReturn<T>.FromITempoReturn(result).Value!;
        }

        MethodInfo stubMatchingOriginal = GetMatchingStubToPatch(__originalMethod);
        HarmonyMethod harmonyStandin = new(stubMatchingOriginal)
        {
            reversePatchType = HarmonyReversePatchType.Snapshot
        };
        MethodInfo target = Harmony.ReversePatch(__originalMethod, harmonyStandin);
        return await (Task<T>)target.Invoke(__instance, __args)!;

    }

    private static MethodInfo GetMatchingStubToPatch(MethodInfo methodInfo)
    {
        DynamicMethod dm = new(methodInfo.Name, methodInfo.ReturnType, GetTypesForStub(methodInfo).ToArray());
        ILGenerator ilGen = dm.GetILGenerator();
        ilGen.Emit(OpCodes.Nop);
        ilGen.Emit(OpCodes.Newobj, typeof(Exception).DeclaredConstructor());
        ilGen.Emit(OpCodes.Throw);
        return dm;
    }

    private static IEnumerable<Type> GetTypesForStub(MethodInfo methodInfo)
    {
        if (!methodInfo.IsStatic)
        {
            yield return methodInfo.DeclaringType!;
        }

        foreach (ParameterInfo pi in methodInfo.GetParameters())
        {
            yield return pi.ParameterType;
        }
    }

    private static async Task<(ITempoReturn, object[])> TempoPrefixWrapperAsync(object instance, string[] busNames, object[] busValues, ITempoReturn isContinue, MethodInfo originalMethod)
    {
        foreach (TempoPatchInfo ti in PrefixMethods[originalMethod]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            PrefixDelegate prefixDelegate = ti.GeneratePrefixDelegate();
            switch (prefixDelegate)
            {
                case TempoReturnPrefix tempoReturnPrefix:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = tempoReturnPrefix(instance, busNames, busValues);
                    }
                    break;
                case TempoTaskReturnPrefixAsync tempoTaskReturnPrefixAsync:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = await tempoTaskReturnPrefixAsync(instance, busNames, busValues);
                    }
                    break;
                case TempoVoidPrefix tempoVoidPrefix:
                    tempoVoidPrefix(instance, busNames, busValues);
                    break;
                case TempoTaskPrefixAsync tempoTaskPrefixAsync:
                    await tempoTaskPrefixAsync(instance, busNames, busValues);
                    break;
            }
        }
        return (isContinue, busValues);
    }

    public static async Task TempoPostfixWrapperVoid(Task __result, object __instance, object[] __args, MethodInfo __originalMethod)
    {
        await __result;
        string[] names = ParameterBusSchedule[__originalMethod];
        foreach (TempoPatchInfo ti in PostfixMethods[__originalMethod]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            PostfixVoidDelegate postfixDelegate = ti.GeneratePostfixVoidDelegate();
            switch (postfixDelegate)
            {
                case TempoTaskPostfix tempoTaskPostfix:
                    await tempoTaskPostfix(__instance, names, __args);
                    break;
                case TempoVoidPostfix tempoVoidPostfix:
                    tempoVoidPostfix(__instance, names, __args);
                    break;
            }
        }
    }

    public static async Task<TResult> TempoPostfixWrapperValue<TResult>(Task<TResult> __result, object __instance, object[] __args, MethodInfo __originalMethod)
    {
        TResult result = await __result;
        string[] names = ParameterBusSchedule[__originalMethod];
        foreach (TempoPatchInfo ti in PostfixMethods[__originalMethod]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            PostfixValueDelegate<TResult> postfixValueDelegate = ti.GeneratePostfixValueDelegate<TResult>();
            switch (postfixValueDelegate)
            {
                case TempoResultPostfix<TResult> tempoResultPostfix:
                    result = tempoResultPostfix(result, __instance, names, __args);
                    break;
                case TempoTaskResultPostfix<TResult> tempoTaskResultPostfix:
                    result = await tempoTaskResultPostfix(result, __instance, names, __args);
                    break;
            }
        }

        return result;
    }

    private static bool TempoPrefixWrapperVoid<T>(ref T __instance) where T : struct, IAsyncStateMachine
    {
        MethodInfo originalMethod = TargetMethodLookup[typeof(T)];
        ref int state = ref AccessTools.StructFieldRefAccess<T, int>(ref __instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[originalMethod];
            object[] values = CallBusIfRequired(names, ref __instance, originalMethod);
            if (AccessTools.GetDeclaredFields(typeof(T)).Any(fi => fi.Name == "<>4__this"))
            {
                ref object instance = ref AccessTools.StructFieldRefAccess<T, object>(ref __instance, "<>4__this");
                awaiter = TempoPrefixWrapperAsync(instance, names, values, TempoReturn.Continue(), originalMethod).GetAwaiter();
            }
            else
            {
                awaiter = TempoPrefixWrapperAsync(null!, names, values, TempoReturn.Continue(), originalMethod).GetAwaiter();
            }
            
            if (!awaiter.IsCompleted)
            {
                ref AsyncTaskMethodBuilder builder = ref AccessTools.StructFieldRefAccess<T, AsyncTaskMethodBuilder>(ref __instance, "<>t__builder");
                builder.AwaitOnCompleted(ref awaiter, ref __instance);
                TempoPrefixAwaiter[__instance.GetHashCode()] = awaiter;
                return false;
            }

        }
        else if (state != ExecutingTempoPrefixesState || !TempoPrefixAwaiter.Remove(__instance.GetHashCode(), out awaiter))
        {
            return true;
        }

        (ITempoReturn result, object[] busValues) = awaiter.GetResult();
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder builder = ref AccessTools.StructFieldRefAccess<T, AsyncTaskMethodBuilder>(ref  __instance, "<>t__builder");
            builder.SetResult();
            return false;
        }
        WriteBackParamsToStateMachine(ref __instance, busValues, originalMethod);
        state = -1;
        return true;
    }

    private static bool TempoPrefixWrapperValue<TState, TReturn>(ref TState __instance) where TState : struct, IAsyncStateMachine
    {
        MethodInfo originalMethod = TargetMethodLookup[typeof(TState)];
        ref int state = ref AccessTools.StructFieldRefAccess<TState, int>(ref __instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[originalMethod];
            object[] values = CallBusIfRequired(names, ref __instance, originalMethod);
            if (AccessTools.GetDeclaredFields(typeof(TState)).Any(fi => fi.Name == "<>4__this"))
            {
                ref object instance = ref AccessTools.StructFieldRefAccess<TState, object>(ref __instance, "<>4__this");
                awaiter = TempoPrefixWrapperAsync(instance, names, values, TempoReturn<TReturn>.Continue(), originalMethod).GetAwaiter();
            }
            else
            {
                awaiter = TempoPrefixWrapperAsync(null!, names, values, TempoReturn<TReturn>.Continue(), originalMethod).GetAwaiter();
            }
            if (!awaiter.IsCompleted)
            {
                ref AsyncTaskMethodBuilder<TReturn> builder = ref AccessTools.StructFieldRefAccess<TState, AsyncTaskMethodBuilder<TReturn>>(ref __instance, "<>t__builder");
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref __instance);
                TempoPrefixAwaiter[__instance.GetHashCode()] = awaiter;
                return false;
            }
        }
        else if (state != ExecutingTempoPrefixesState || !TempoPrefixAwaiter.Remove(__instance.GetHashCode(), out awaiter))
        {
            return true;
        }

        (ITempoReturn iResult, object[] busValues) = awaiter.GetResult();
        TempoReturn<TReturn> result = TempoReturn<TReturn>.FromITempoReturn(iResult);
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder<TReturn> builder = ref AccessTools.StructFieldRefAccess<TState, AsyncTaskMethodBuilder<TReturn>>(ref __instance, "<>t__builder");
            builder.SetResult(result.Value!);
            return false;
        }
        WriteBackParamsToStateMachine(ref __instance, busValues, originalMethod);
        state = -1;
        return true;
    }

    private static void WriteBackParamsToStateMachine<TState>(ref TState asyncStateMachine, object[] busValues, MethodInfo originalMethod) where TState : struct, IAsyncStateMachine
    {
        string[] busNames = ParameterBusSchedule[originalMethod];
        foreach (FieldInfo field in typeof(TState).GetDeclaredFields())
        {
            int indexOnBus = busNames.IndexOf(field.Name);
            if (indexOnBus == -1)
            {
                continue;
            }

            if (field.FieldType.IsValueType)
            {
                typeof(TempoPatchInfo).DeclaredMethod(nameof(WriteValueByRef))
                    .MakeGenericMethod(typeof(TState), field.FieldType)
                    .CreateDelegate<ValueRefWriter<TState>>()(ref asyncStateMachine, field, busValues[indexOnBus]);
            }
            else
            {
                ref object refToField = ref AccessTools.StructFieldRefAccess<TState, object>(ref asyncStateMachine, field);
                refToField = busValues[indexOnBus];
            }
        }
    }

    private static void WriteValueByRef<TState, TField>(ref TState asyncStateMachine, FieldInfo field, object value)
        where TState : struct, IAsyncStateMachine where TField : struct
    {
        ref TField fieldRef = ref AccessTools.StructFieldRefAccess<TState, TField>(ref asyncStateMachine, field);
        fieldRef = (TField)value;
    }
}