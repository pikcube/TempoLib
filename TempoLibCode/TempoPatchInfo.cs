using System.Data;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace TempoLib.TempoLibCode;

public class TempoPatchInfo
{
    public TempoPatchInfo(Type type, string methodName, MethodInfo? prefix = null, MethodInfo? postfix = null,
        int priority = Priority.Normal) : this(AccessTools.DeclaredMethod(type, methodName), AccessTools.DeclaredMethod(type, methodName).StateMachineType(), prefix, postfix, priority)
    {
    }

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
    private PrefixDelegate? PrefixDelegate { get; set; }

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
        PrefixDelegate = GeneratePrefixDelegate();
        TestPrefixArguments(ParameterBusSchedule[StateMachine]);
        PrefixMethods[StateMachine].Add(this);
    }

    private PrefixDelegate GeneratePrefixDelegate()
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        if (Prefix.ReturnType.IsGenericType && Prefix.ReturnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type taskGenericParameter = Prefix.ReturnType.GenericTypeArguments.SingleOrDefault() ?? throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
            if (taskGenericParameter == typeof(ITempoReturn) || taskGenericParameter.IsAssignableTo(typeof(ITempoReturn)))
            {
                return (Func<object, string[], object[], Task<ITempoReturn>>)GenerateMappedPrefixDelegate<Task<ITempoReturn>>;
            }

            throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
        }

        if (Prefix.ReturnType == typeof(Task))
        {
            return (Func<object, string[], object[], Task>)GenerateMappedPrefixDelegate<Task>;
        }

        throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
    }

    //This function executes the prefix method, but first it needs to map values on the state machine and parameter bus to the arguments in the prefix
    private T GenerateMappedPrefixDelegate<T>(object stateMachine, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        FieldInfo thisField = AccessTools.DeclaredField(stateMachine.GetType(), "<>4__this");

        List<object?> arguments = GenerateArguments(stateMachine, busNames, busValues, thisField);

        object result = Prefix.Invoke(stateMachine, [.. arguments]) ?? throw new NoNullAllowedException("Method must return a task");
        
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

    private List<object?> GenerateArguments(object stateMachine, string[] busNames, object[] busValues, FieldInfo thisField)
    {
        List<object?> arguments = [];
        foreach (string patchParameterName in Prefix!.GetParameters().Select(pi => pi.Name ?? string.Empty))
        {
            if (patchParameterName == "__instance")
            {
                arguments.Add(thisField.GetValue(stateMachine));
                continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);


            FieldInfo? fieldOnStateMachine = AccessTools.GetDeclaredFields(stateMachine.GetType())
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
            TempoHarmony.Patch(StateMachine.DeclaredMethod("MoveNext"), new HarmonyMethod(TempoPrefixWrapperVoid, priority: Priority.First));
            return;
        }

        Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
        MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixWrapperValue))
            .MakeGenericMethod(generics);

        TempoHarmony.Patch(StateMachine.DeclaredMethod("MoveNext"), new HarmonyMethod(method, priority: Priority.First));
    }

    private static object[] CallBusIfRequired(Type busKey)
    {
        return ParameterBusStation.TryGetValue(busKey, out object[]? bus) ? bus : [];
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

    private static bool TempoPrefixWrapperVoid(ref object __instance)
    {
        FieldInfo stateField = AccessTools.DeclaredField(__instance.GetType(), "<>1__state");
        int state = (int)(stateField.GetValue(__instance) ?? throw new Exception("Could not find state"));
        TaskAwaiter<ITempoReturn> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[__instance.GetType()];
            object[] values = CallBusIfRequired(__instance.GetType()); 
            awaiter = TempoPrefixWrapperAsync(__instance, names, values).GetAwaiter();
            if (!awaiter.IsCompleted)
            {
                stateField.SetValue(__instance, state);
                AsyncTaskMethodBuilder builder = (AsyncTaskMethodBuilder?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
                IAsyncStateMachine stateMachine = (IAsyncStateMachine)__instance;
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
                AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").SetValue(__instance, builder);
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
            stateField.SetValue(__instance, -2);
            AsyncTaskMethodBuilder builder = (AsyncTaskMethodBuilder?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
            builder.SetResult();
            return false;
        }

        stateField.SetValue(__instance, -1);
        return true;
    }

    private static bool TempoPrefixWrapperValue<T>(ref object __instance)
    {
        FieldInfo stateField = AccessTools.DeclaredField(__instance.GetType(), "<>1__state");
        int state = (int)(stateField.GetValue(__instance) ?? throw new Exception("Could not find state"));
        TaskAwaiter<ITempoReturn> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[__instance.GetType()];
            object[] values = CallBusIfRequired(__instance.GetType());
            awaiter = TempoPrefixWrapperAsync(__instance, names, values).GetAwaiter();
            if (!awaiter.IsCompleted)
            {
                stateField.SetValue(__instance, state);
                AsyncTaskMethodBuilder<T> builder = (AsyncTaskMethodBuilder<T>?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
                IAsyncStateMachine stateMachine = (IAsyncStateMachine)__instance;
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
                AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").SetValue(__instance, builder);
                TempoPrefixAwaiter[__instance.GetHashCode()] = awaiter;
                return false;
            }
        }
        else if (state != ExecutingTempoPrefixesState || !TempoPrefixAwaiter.Remove(__instance.GetHashCode(), out awaiter))
        {
            return true;
        }

        TempoReturn<T> result = TempoReturn<T>.FromITempoReturn(awaiter.GetResult());
        if (!result.IsContinuation)
        {
            stateField.SetValue(__instance, -2);
            AsyncTaskMethodBuilder<T> builder = (AsyncTaskMethodBuilder<T>?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
            builder.SetResult(result.Value!);
            return false;
        }

        stateField.SetValue(__instance, -1);

        return true;
    }

    private static async Task<ITempoReturn> TempoPrefixWrapperAsync(object __instance, string[] busNames, object[] busValues)
    {
        ITempoReturn isContinue = TempoReturn.Continue();
        foreach (PrefixDelegate? prefixDelegate in PrefixMethods[__instance.GetType()].OrderByDescending(ti => ti.TempoPatchPriority).Select(ti => ti.PrefixDelegate))
        {
            switch (prefixDelegate)
            {
                case Func<object, string[], object[], Task<ITempoReturn>> func:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = await func(__instance, busNames, busValues);
                    }
                    break;
                case Func<object, string[], object[], Task> func1:
                    await func1(__instance, busNames, busValues);
                    break;
            }
        }

        return isContinue;
    }
}