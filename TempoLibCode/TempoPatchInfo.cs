using System.Data;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace TempoLib.TempoLibCode;

public class TempoPatchInfo
{ 
    public TempoPatchInfo(MethodInfo targetMethod, Type stateMachineType, MethodInfo? prefix = null, MethodInfo? postfix = null, int priority = Priority.Normal)
    {
        TargetMethod = targetMethod;
        StateMachine = stateMachineType;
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
    private Type StateMachine { get; }
    private MethodInfo? Prefix { get; }
    private MethodInfo? Postfix { get; }
    private int TempoPatchPriority { get; }
    private delegate void ValueRefWriter<TState>(ref TState asyncStateMachine, FieldInfo field, object value);
    private static Harmony TempoHarmony { get; } = MainFile.HarmonyInstance;
    private static Dictionary<Type, List<TempoPatchInfo>> PrefixMethods { get; } = [];
    private static Dictionary<Type, List<TempoPatchInfo>> PostfixMethods { get; } = [];
    private static Dictionary<int, TaskAwaiter<(ITempoReturn, object[])>> TempoPrefixAwaiter { get; } = [];
    private static Dictionary<Type, string[]> ParameterBusSchedule { get; } = [];
    private static Dictionary<Type, object[]> ParameterBusStation { get; } = [];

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

    private void PatchPrefix()
    {
        CreateHarmonyPrefixPatchIfNecessary();
        TestArguments(ParameterBusSchedule[StateMachine], false);
        PrefixMethods[StateMachine].Add(this);
    }

    private void PatchPostfix()
    {
        CreateHarmonyPostfixPatchIfNecessary();
        TestArguments(ParameterBusSchedule[StateMachine], TargetMethod.ReturnType.GenericTypeArguments.Length != 0);
        PostfixMethods[StateMachine].Add(this);
    }

    private void CreateHarmonyPrefixPatchIfNecessary()
    {
        if (PrefixMethods.ContainsKey(StateMachine))
        {
            return;
        }

        PrefixMethods[StateMachine] = [];

        ParameterBusSchedule[StateMachine] = [.. TargetMethod.GetParameters().Select(pi => pi.Name ?? string.Empty)];

        if (IsParameterBusRequired(TargetMethod, StateMachine))
        {
            TempoHarmony.Patch(TargetMethod, new HarmonyMethod(BusParametersForAsyncPrefix, priority: Priority.Last));
        }

        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo prefixMethod = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixWrapperVoid)).MakeGenericMethod(StateMachine);
            TempoHarmony.Patch(StateMachine.DeclaredMethod("MoveNext"), new HarmonyMethod(prefixMethod, priority: Priority.First));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixWrapperValue))
                .MakeGenericMethod(StateMachine, generics.Single());

            TempoHarmony.Patch(StateMachine.DeclaredMethod("MoveNext"), new HarmonyMethod(method, priority: Priority.First));
        }
    }

    private void CreateHarmonyPostfixPatchIfNecessary()
    {
        if (PostfixMethods.ContainsKey(StateMachine))
        {
            return;
        }

        PostfixMethods[StateMachine] = [];

        ParameterBusSchedule[StateMachine] = [.. TargetMethod.GetParameters().Select(pi => pi.Name ?? string.Empty)];

        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPostfixWrapperVoid)).MakeGenericMethod(StateMachine);
            TempoHarmony.Patch(TargetMethod, postfix: new HarmonyMethod(method, priority: Priority.First));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPostfixWrapperValue))
                .MakeGenericMethod(StateMachine, generics.Single());

            TempoHarmony.Patch(TargetMethod, new HarmonyMethod(method, priority: Priority.First));
        }
    }

    private void TestArguments(string[] busNames, bool isPostfixWithReturn)
    {
        foreach (string patchParameterName in Prefix!.GetParameters().Select(pi => pi.Name ?? string.Empty))
        {
            switch (patchParameterName)
            {
                case "__instance" when TargetMethod.ReturnType is { IsAbstract: true, IsSealed: true }:
                    throw new Exception("Can't inject instance of static type");
                case "__result" when !isPostfixWithReturn:
                    throw new Exception("Can't inject the result into a postfix");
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

    private PrefixDelegate GeneratePrefixDelegate<T>()
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        if (Prefix.ReturnType == typeof(void))
        {
            return (TempoVoidPrefix)GenerateMappedPrefixDelegate<T>;
        }

        if (Prefix.ReturnType.IsAssignableTo(typeof(ITempoReturn)))
        {
            return (TempoReturnPrefix)GenerateMappedPrefixDelegate<T, ITempoReturn>;
        }

        if (Prefix.ReturnType.IsGenericType && Prefix.ReturnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type taskGenericParameter = Prefix.ReturnType.GenericTypeArguments.SingleOrDefault() ?? throw new Exception("Prefix must return void, ITempoReturn, Task, or Task<ITempoReturn>");
            if (taskGenericParameter == typeof(ITempoReturn) || taskGenericParameter.IsAssignableTo(typeof(ITempoReturn)))
            {
                return (TempoTaskReturnPrefixAsync)GenerateMappedPrefixDelegate<T, Task<ITempoReturn>>;
            }

            throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
        }

        if (Prefix.ReturnType == typeof(Task))
        {
            return (TempoTaskPrefixAsync)GenerateMappedPrefixDelegate<T, Task>;
        }

        throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
    }

    private void GenerateMappedPrefixDelegate<TState>(object instance, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArguments<TState>(busNames, busValues, instance, Prefix.GetParameters())
        ];

        Prefix.Invoke(null, arguments);
        WriteBackRefs(Prefix.GetParameters(), arguments, busNames, busValues);
    }

    private T GenerateMappedPrefixDelegate<TState, T>(object instance, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments = [.. GenerateArguments<TState>(busNames, busValues, instance, Prefix.GetParameters())];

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

    private List<object?> GenerateArguments<TState>(string[] busNames, object[] busValues, object instance, ParameterInfo[] parameterStrings)
    {
        List<object?> arguments = [];
        foreach (ParameterInfo pi in parameterStrings)
        {
            string patchParameterName = pi.Name ?? string.Empty;
            switch (patchParameterName)
            {
                case "__args":
                    arguments.Add(GenerateArguments<TState>(busNames, busValues, instance, TargetMethod.GetParameters()).Cast<object>().ToArray());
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

            arguments.Add(AccessTools.DeclaredField(instance.GetType(), nameOnBus[3..]).GetValue(instance));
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

    private static object[] CallBusIfRequired<T>(string[] names, ref T asyncStateMachine) where T : struct, IAsyncStateMachine
    {
        if (ParameterBusStation.Remove(typeof(T), out object[]? bus))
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

    private static void BusParametersForAsyncPrefix(MethodBase __originalMethod, object[] __args)
    {
        Type stateMachine = __originalMethod.StateMachineType();
        ParameterBusStation[stateMachine] = __args;
    }

    private static bool IsParameterBusRequired(MethodInfo targetMethod, Type stateMachine)
    {
        List<string> fieldNames = stateMachine.GetFieldNames();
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

    private static bool TempoPrefixWrapperVoid<T>(ref T __instance) where T : struct, IAsyncStateMachine
    {
        ref int state = ref AccessTools.StructFieldRefAccess<T, int>(ref __instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[__instance.GetType()];
            object[] values = CallBusIfRequired(names, ref __instance);
            if (AccessTools.GetDeclaredFields(typeof(T)).Any(fi => fi.Name == "<>4__this"))
            {
                ref object instance = ref AccessTools.StructFieldRefAccess<T, object>(ref __instance, "<>4__this");
                awaiter = TempoPrefixWrapperAsync<T>(instance, names, values, TempoReturn.Continue()).GetAwaiter();
            }
            else
            {
                awaiter = TempoPrefixWrapperAsync<T>(null!, names, values, TempoReturn.Continue()).GetAwaiter();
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
        WriteBackParamsToStateMachine(ref __instance, busValues);
        state = -1;
        return true;
    }

    private static bool TempoPrefixWrapperValue<TState, TReturn>(ref TState __instance) where TState : struct, IAsyncStateMachine
    {
        ref int state = ref AccessTools.StructFieldRefAccess<TState, int>(ref __instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[typeof(TState)];
            object[] values = CallBusIfRequired(names, ref __instance);
            ref object instance = ref AccessTools.StructFieldRefAccess<TState, object>(ref __instance, "<>4__this");
            awaiter = TempoPrefixWrapperAsync<TState>(instance, names, values, TempoReturn<TReturn>.Continue()).GetAwaiter();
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
        WriteBackParamsToStateMachine(ref __instance, busValues);
        state = -1;
        return true;
    }

    private static void WriteBackParamsToStateMachine<TState>(ref TState asyncStateMachine, object[] busValues) where TState : struct, IAsyncStateMachine
    {
        string[] busNames = ParameterBusSchedule[typeof(TState)];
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

    private static async Task<(ITempoReturn, object[])> TempoPrefixWrapperAsync<T>(object instance, string[] busNames, object[] busValues, ITempoReturn isContinue)
    {
        foreach (TempoPatchInfo ti in PrefixMethods[typeof(T)]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            PrefixDelegate prefixDelegate = ti.GeneratePrefixDelegate<T>();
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

    public static async Task TempoPostfixWrapperVoid<TState>(Task __result, object __instance, object[] __args)
    {
        await __result;
        string[] names = ParameterBusSchedule[typeof(TState)];
        foreach (TempoPatchInfo ti in PostfixMethods[typeof(TState)]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {


        }
    }

    public static async Task<TResult> TempoPostfixWrapperValue<TState, TResult>(Task<TResult> __result, object __instance, object[] __args)
    {
        TResult result = await __result;

        foreach (TempoPatchInfo ti in PostfixMethods[typeof(TState)]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            
            
        }

        return result;
    }
}