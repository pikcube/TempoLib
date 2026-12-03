using System.Data;
using System.Reflection;
using System.Runtime.CompilerServices;
using BaseLib.Extensions;
using HarmonyLib;
using MegaCrit.Sts2.Core.Extensions;

namespace TempoLib.TempoLibCode;

public class TempoInfo(MethodInfo targetMethod, Type stateMachine, Type returnType, MethodInfo? prefix = null, MethodInfo? postfix = null)
{
    public MethodInfo TargetMethod { get; } = targetMethod;
    public Type StateMachine { get; } = stateMachine;
    public Type ReturnType { get; } = returnType;
    public MethodInfo? Prefix { get; } = prefix;
    public MethodInfo? Postfix { get; } = postfix;

    public static Harmony TempoHarmony { get; } = MainFile.HarmonyInstance;
    private static Dictionary<Type, List<PrefixDelegate>> PrefixMethods { get; } = [];
    public static Dictionary<int, TaskAwaiter<ITempoReturn>> TempoPrefixAwaiter { get; } = [];
    public static Dictionary<Type, (ParameterInfo[], object[])> ParameterBusStation { get; } = [];

    internal static bool IsTaskReturningMethod(MethodInfo method, Type returnType)
    {
        return (method.ReturnType == returnType && returnType.IsAssignableTo(typeof(Task))) || method.ReturnType == typeof(Task);
    }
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
        PrefixMethods[StateMachine].Add(GeneratePrefixDelegate());
    }

    private PrefixDelegate GeneratePrefixDelegate()
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        if (Prefix.ReturnType == typeof(Task<ITempoReturn>))
        {
            return (Func<object, Task<ITempoReturn>>)Generate<Task<ITempoReturn>>;
        }

        return (Func<object, Task>)Generate<Task>;
    }

    private T Generate<T>(object stateMachine)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        FieldInfo thisField = AccessTools.DeclaredField(stateMachine.GetType(), "<>4__this");

        (ParameterInfo[] parameters, object[] values) = ParameterBusStation[stateMachine.GetType()];

        List<object?> arguments = [];
        foreach (ParameterInfo parameterInfo in Prefix.GetParameters())
        {
            if (parameterInfo.Name == "__instance")
            {
                arguments.Add(thisField.GetValue(stateMachine));
                continue;
            }

            FieldInfo? fieldOnStateMachine = AccessTools.GetDeclaredFields(stateMachine.GetType())
                .FirstOrDefault(fi => fi.Name == parameterInfo.Name);

            if (fieldOnStateMachine is not null)
            {
                arguments.Add(fieldOnStateMachine.GetValue(stateMachine));
                continue;
            }

            int indexOnBus = parameters.FirstIndex(p => p.Name != parameterInfo.Name);
            if (indexOnBus != -1)
            {
                arguments.Add(values[indexOnBus]);
            }

            if (parameterInfo.Name?.StartsWith("___") is not true)
            {
                throw new Exception("Could not find parameter to inject");
            }

            arguments.Add(AccessTools.DeclaredField(thisField.GetValue(stateMachine)?.GetType(), parameterInfo.Name[3..]).GetValue(thisField.GetValue(stateMachine)));
        }

        return (T?)Prefix.Invoke(stateMachine, [.. arguments]) ?? throw new Exception("Method did not return a task");
    }

    private void CreateHarmonyPrefixPatchIfNecessary()
    {
        if (PrefixMethods.ContainsKey(StateMachine))
        {
            return;
        }

        PrefixMethods[StateMachine] = [];

        if (IsParameterBusRequired(TargetMethod, StateMachine))
        {
            TempoHarmony.Patch(TargetMethod, new HarmonyMethod(BusParametersForAsyncPrefix));
        }

        if (TargetMethod.ReturnType == typeof(Task))
        {
            TempoHarmony.Patch(StateMachine.DeclaredMethod("MoveNext"), new HarmonyMethod(TempoPrefixWrapperVoid));
            return;
        }

        Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
        MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoInfo), nameof(TempoPrefixWrapperValue))
            .MakeGenericMethod(generics);

        TempoHarmony.Patch(StateMachine.DeclaredMethod("MoveNext"), new HarmonyMethod(method));
    }

    public static void BusParametersForAsyncPrefix(MethodBase __originalMethod, object[] __args)
    {
        Type stateMachine = __originalMethod.StateMachineType();
        ParameterBusStation[stateMachine] = (__originalMethod.GetParameters(), __args);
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
        
    }

    public static bool TempoPrefixWrapperVoid(ref object __instance)
    {
        FieldInfo stateField = AccessTools.DeclaredField(__instance.GetType(), "<>1__state");
        int state = (int)(stateField.GetValue(__instance) ?? throw new Exception("Could not find state"));
        if (state == -1)
        {
            state = CheckOutState();
            TaskAwaiter<ITempoReturn> awaiter = TempoPrefixWrapperAsync(__instance).GetAwaiter();
            TempoPrefixAwaiter[state] = awaiter;
            if (!awaiter.IsCompleted)
            {
                stateField.SetValue(__instance, state);
                AsyncTaskMethodBuilder builder = (AsyncTaskMethodBuilder?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
                IAsyncStateMachine stateMachine = (IAsyncStateMachine)__instance;
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
                AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").SetValue(__instance, builder);
                return false;
            }
        }

        if (!TempoPrefixAwaiter.Remove(state, out TaskAwaiter<ITempoReturn> awaiter2))
        {
            return true;
        }

        ITempoReturn result = awaiter2.GetResult();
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

    public static bool TempoPrefixWrapperValue<T>(object __instance)
    {
        FieldInfo stateField = AccessTools.DeclaredField(__instance.GetType(), "<>1__state");
        int state = (int)(stateField.GetValue(__instance) ?? throw new Exception("Could not find state"));
        if (state == -1)
        {
            state = CheckOutState();
            TaskAwaiter<ITempoReturn> awaiter = TempoPrefixWrapperAsync<T>(__instance).GetAwaiter();
            TempoPrefixAwaiter[state] = awaiter;
            if (!awaiter.IsCompleted)
            {
                stateField.SetValue(__instance, state);
                AsyncTaskMethodBuilder<T> builder = (AsyncTaskMethodBuilder<T>?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
                IAsyncStateMachine stateMachine = (IAsyncStateMachine)__instance;
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
                AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").SetValue(__instance, builder);
                return false;
            }
        }

        if (!TempoPrefixAwaiter.Remove(state, out TaskAwaiter<ITempoReturn> awaiter2))
        {
            return true;
        }

        TempoReturn<T> result = TempoReturn<T>.FromITempoReturn(awaiter2.GetResult());
        if (!result.IsContinuation)
        {
            stateField.SetValue(__instance, -2);
            AsyncTaskMethodBuilder<T> builder = (AsyncTaskMethodBuilder<T>?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
            builder.SetResult((T?)result.ReturnValue!);
            return false;
        }

        stateField.SetValue(__instance, -1);

        return true;
    }

    private static int CheckOutState()
    {
        lock (TempoPrefixAwaiter)
        {
            int n;
            for (n = -10; TempoPrefixAwaiter.ContainsKey(n); --n)
            {
            }
            TempoPrefixAwaiter[n] = new TaskAwaiter<ITempoReturn>();
            return n;
        }
    }

    public static async Task<ITempoReturn> TempoPrefixWrapperAsync(object __instance)
    {
        TempoReturn isContinue = TempoReturn.Continue();
        foreach (PrefixDelegate prefixDelegate in PrefixMethods[__instance.GetType()])
        {
            switch (prefixDelegate)
            {
                case Func<object, Task<ITempoReturn>> func:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = TempoReturn.FromITempoReturn(await func(__instance));
                    }
                    break;
                case Func<object, Task> func1:
                    await func1(__instance);
                    break;
            }
        }

        return isContinue;
    }

    public static async Task<ITempoReturn> TempoPrefixWrapperAsync<T>(object __instance)
    {
        TempoReturn<T> isContinue = TempoReturn<T>.Continue();
        foreach (PrefixDelegate prefixDelegate in PrefixMethods[__instance.GetType()])
        {
            switch (prefixDelegate)
            {
                case Func<object, Task<ITempoReturn>> func:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = TempoReturn<T>.FromITempoReturn(await func(__instance));
                    }
                    break;
                case Func<object, Task> func1:
                    await func1(__instance);
                    break;
            }
        }

        return isContinue;
    }
}