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
    private static Harmony TempoHarmony { get; } = MainFile.HarmonyInstance;
    private static Dictionary<Type, List<TempoPatchInfo>> PrefixMethods { get; } = [];
    private static Dictionary<int, TaskAwaiter<ITempoReturn>> TempoPrefixAwaiter { get; } = [];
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
        TestPrefixArguments(ParameterBusSchedule[StateMachine]);
        PrefixMethods[StateMachine].Add(this);
    }

    private PrefixDelegate<T> GeneratePrefixDelegate<T>()
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        if (Prefix.ReturnType == typeof(void))
        {
            return (Action<T, string[], object[]>)GenerateMappedPrefixDelegate;
        }

        if (Prefix.ReturnType.IsAssignableTo(typeof(ITempoReturn)))
        {
            return (Func<T, string[], object[], ITempoReturn>)GenerateMappedPrefixDelegate<T, ITempoReturn>;
        }

        if (Prefix.ReturnType.IsGenericType && Prefix.ReturnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type taskGenericParameter = Prefix.ReturnType.GenericTypeArguments.SingleOrDefault() ?? throw new Exception("Prefix must return void, ITempoReturn, Task, or Task<ITempoReturn>");
            if (taskGenericParameter == typeof(ITempoReturn) || taskGenericParameter.IsAssignableTo(typeof(ITempoReturn)))
            {
                return (Func<T, string[], object[], Task<ITempoReturn>>)GenerateMappedPrefixDelegate<T, Task<ITempoReturn>>;
            }

            throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
        }

        if (Prefix.ReturnType == typeof(Task))
        {
            return (Func<T, string[], object[], Task>)GenerateMappedPrefixDelegate<T, Task>;
        }

        throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
    }

    private void GenerateMappedPrefixDelegate<TState>(TState stateMachine, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        FieldInfo thisField = AccessTools.DeclaredField(typeof(TState), "<>4__this");

        List<object?> arguments = GenerateArguments(stateMachine, busNames, busValues, thisField, Prefix.GetParameters().Select(pi => pi.Name ?? string.Empty));

        Prefix.Invoke(stateMachine, [.. arguments]);
    }

    private T GenerateMappedPrefixDelegate<TState, T>(TState stateMachine, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        FieldInfo thisField = AccessTools.DeclaredField(typeof(TState), "<>4__this");

        List<object?> arguments = GenerateArguments(stateMachine, busNames, busValues, thisField, Prefix.GetParameters().Select(pi => pi.Name ?? string.Empty));

        object result = Prefix.Invoke(stateMachine, [.. arguments]) ?? throw new NoNullAllowedException("Method must return a valid type");
        
        if (result is T t)
        {
            return t;
        }
        
        return (T)AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(Reboxxer))
            .MakeGenericMethod(result.GetType().GenericTypeArguments)
            .Invoke(null, [result])!;
    }

    private void TestPrefixArguments(string[] busNames)
    {
        foreach (string patchParameterName in Prefix!.GetParameters().Select(pi => pi.Name ?? string.Empty))
        {
            if (patchParameterName == "__instance")
            {
                if (TargetMethod.ReturnType is { IsAbstract: true, IsSealed: true })
                {
                    throw new Exception("Can't inject instance of static type");
                }
                continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);

            if (indexOnBus != -1)
            {
                continue;
            }

            FieldInfo? fieldOnStateMachine = AccessTools.GetDeclaredFields(StateMachine)
                .FirstOrDefault(fi => fi.Name == nameOnBus);

            if (fieldOnStateMachine is not null)
            {
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }
        }
    }

    private static List<object?> GenerateArguments<TState>(TState stateMachine, string[] busNames, object[] busValues, FieldInfo thisField, IEnumerable<string> pStrings)
    {
        List<object?> arguments = [];
        foreach (string patchParameterName in pStrings)
        {
            switch (patchParameterName)
            {
                case "__args":
                    arguments.Add(GenerateArguments(stateMachine, busNames, busValues, thisField, busNames).Cast<object>().ToArray());
                    continue;
                case "__instance":
                    arguments.Add(thisField.GetValue(stateMachine));
                    continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);


            FieldInfo? fieldOnStateMachine = AccessTools.GetDeclaredFields(typeof(TState))
                .FirstOrDefault(fi => fi.Name == nameOnBus);

            if (fieldOnStateMachine is not null)
            {
                arguments.Add(fieldOnStateMachine.GetValue(stateMachine));
                continue;
            }
            
            if (indexOnBus != -1)
            {
                arguments.Add(busValues[indexOnBus]);
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }

            arguments.Add(AccessTools.DeclaredField(thisField.GetValue(stateMachine)?.GetType(), nameOnBus[3..]).GetValue(thisField.GetValue(stateMachine)));
        }

        return arguments;
    }

    private static async Task<ITempoReturn> Reboxxer<T>(Task<T> result) where T : ITempoReturn => await result;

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

    private void CreateHarmonyPrefixPatchIfNecessary()
    {
        if (PrefixMethods.ContainsKey(StateMachine))
        {
            return;
        }

        PrefixMethods[StateMachine] = [];

        ParameterBusSchedule.Add(StateMachine, [.. TargetMethod.GetParameters().Select(pi => pi.Name ?? string.Empty)]);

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

    private static object[] CallBusIfRequired(Type busKey)
    {
        return ParameterBusStation.Remove(busKey, out object[]? bus) ? bus : [];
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

    private void PatchPostfix()
    {
        _ = Postfix;
    }

    private static bool TempoPrefixWrapperVoid<T>(ref T __instance) where T : struct, IAsyncStateMachine
    {
        ref int state = ref AccessTools.StructFieldRefAccess<T, int>(ref __instance, "<>1__state");
        TaskAwaiter<ITempoReturn> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[__instance.GetType()];
            object[] values = CallBusIfRequired(__instance.GetType()); 
            awaiter = TempoPrefixWrapperAsync(__instance, names, values, TempoReturn.Continue()).GetAwaiter();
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

        ITempoReturn result = awaiter.GetResult();
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder builder = ref AccessTools.FieldRefAccess<T, AsyncTaskMethodBuilder>(__instance, "<>t__builder");
            builder.SetResult();
            return false;
        }

        state = -1;
        return true;
    }

    private static bool TempoPrefixWrapperValue<TState, TReturn>(ref TState __instance) where TState : struct, IAsyncStateMachine
    {
        ref int state = ref AccessTools.StructFieldRefAccess<TState, int>(ref __instance, "<>1__state");
        TaskAwaiter<ITempoReturn> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[__instance.GetType()];
            object[] values = CallBusIfRequired(__instance.GetType());
            awaiter = TempoPrefixWrapperAsync(__instance, names, values, TempoReturn<TReturn>.Continue()).GetAwaiter();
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

        TempoReturn<TReturn> result = TempoReturn<TReturn>.FromITempoReturn(awaiter.GetResult());
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder<TReturn> builder = ref AccessTools.FieldRefAccess<TState, AsyncTaskMethodBuilder<TReturn>>(__instance, "<>t__builder");
            builder.SetResult(result.Value!);
            return false;
        }

        state = -1;

        return true;
    }

    private static async Task<ITempoReturn> TempoPrefixWrapperAsync<T>(T stateMachine, string[] busNames, object[] busValues, ITempoReturn isContinue)
    {
        foreach (PrefixDelegate<T> prefixDelegate in PrefixMethods[typeof(T)]
                     .OrderByDescending(ti => ti.TempoPatchPriority)
                     .Select(ti => ti.GeneratePrefixDelegate<T>()))
        {
            switch (prefixDelegate)
            {
                case Action<T, string[], object[]> action:
                    action(stateMachine, busNames, busValues);
                    break;
                case Func<T, string[], object[], Task<ITempoReturn>> func:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = await func(stateMachine, busNames, busValues);
                    }
                    break;
                case Func<T, string[], object[], Task> func1:
                    await func1(stateMachine, busNames, busValues);
                    break;
                case Func<T, string[], object[], ITempoReturn> func2:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = func2(stateMachine, busNames, busValues);
                    }
                    break;
            }
        }

        return isContinue;
    }
}