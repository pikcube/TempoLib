using System.Data;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using System.Reflection;
using System.Runtime.CompilerServices;
using BaseLib.Extensions;

namespace TempoLib.TempoLibCode;

//You're recommended but not required to keep all your code in this package and all your assets in the TempoLib folder.
[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "TempoLib"; //At the moment, this is used only for the Logger and harmony names.

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } = new(ModId, MegaCrit.Sts2.Core.Logging.LogType.Generic);
    public static Harmony HarmonyInstance { get; } = new(ModId);

    public static void Initialize()
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        HarmonyInstance.PatchAll(assembly);
    }
}

[HarmonyPatch(typeof(Harmony), nameof(Harmony.PatchAll), typeof(Assembly))]
public static class HarmonyPatchAllPatch
{
    public static void Postfix(Harmony __instance, Assembly assembly)
    {
        AccessTools.GetTypesFromAssembly(assembly).DoIf(type => type.GetCustomAttribute<TempoPatchAttribute>() is not null, PatchType);
    }

    public static void PatchType(Type type)
    {
        TempoPatchAttribute? tpa = type.GetCustomAttribute<TempoPatchAttribute>();
        if (tpa is null)
        {
            return; //todo: Should this throw instead?
        }

        if (tpa.TargetType is null != tpa.MethodName is null)
        {
            throw new InvalidOperationException("Type and Method must both be set or both be null");
        }

        List<TempoInfo> methods = [];

        if (tpa.TargetType is not null && tpa.MethodName is not null)
        {
            MethodInfo method = AccessTools.DeclaredMethod(tpa.TargetType, tpa.MethodName, tpa.ArgumentTypes) ?? throw new Exception("Method not found on type");
            TempoInfo tempo = GenerateTempoInfo(type, method);

            methods.Add(tempo);
        }
        MethodInfo? targetMethodFunc = type.DeclaredMethod("TargetMethod");
        if (targetMethodFunc is not null && targetMethodFunc.ReturnType == typeof(MethodInfo))
        {
            methods.Add(GenerateTempoInfo(type, (MethodInfo?)targetMethodFunc.Invoke(null, null) ?? throw new InvalidOperationException()));
        }

        MethodInfo targetMethodsFunc = type.DeclaredMethod("TargetMethods");
        if (targetMethodsFunc is not null && targetMethodsFunc.ReturnType == typeof(IEnumerable<MethodInfo>))
        {
            IEnumerable<MethodInfo> targets = (IEnumerable<MethodInfo>?)targetMethodsFunc.Invoke(null, null) ?? throw new InvalidOperationException();
            methods.AddRange(targets.Select(t => GenerateTempoInfo(type, t)));
        }

        foreach (TempoInfo ti in methods)
        {
            ti.Patch();
        }
    }

    private static TempoInfo GenerateTempoInfo(Type type, MethodInfo method)
    {
        Type returnType = method.ReturnType;

        if (!returnType.IsAssignableTo(typeof(Task)))
        {
            throw new Exception("Tempo patches can only patch async functions that return a Task.");
        }

        Type stateMachine = method.StateMachineType();

        MethodInfo? prefix = type.GetDeclaredMethods().SingleOrDefault(m =>
            m.Name == "PrefixAsync" || m.GetCustomAttribute<TempoPrefixAsync>() is not null);

        MethodInfo? postfix = type.GetDeclaredMethods().SingleOrDefault(m =>
            m.Name == "PostfixAsync" || m.GetCustomAttribute<TempoPostfixAsync>() is not null);

        TempoInfo tempo = new(method, stateMachine, returnType, prefix, postfix);
        return tempo;
    }
}

public record TempoInfo(MethodInfo TargetMethod, Type StateMachine, Type ReturnType, MethodInfo? Prefix = null, MethodInfo? Postfix = null)
{
    public static Harmony TempoHarmony { get; } = MainFile.HarmonyInstance;

    private static Dictionary<Type, List<PrefixDelegate>> PrefixMethods { get; } = [];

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
        CreateHarmonyPatchIfNecessary();
        PrefixMethods[StateMachine].Add(GeneratePrefixDelegate());
    }

    private PrefixDelegate GeneratePrefixDelegate()
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        if (Prefix.ReturnType == typeof(Task<bool>))
        {
            return (Func<object, Task<bool>>)Generate<Task<bool>>;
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

        List<object?> arguments = [];
        foreach (ParameterInfo parameterInfo in Prefix.GetParameters())
        {
            if (parameterInfo.Name == "__instance")
            {
                arguments.Add(thisField.GetValue(stateMachine));
                continue;
            }

            FieldInfo? fieldOnStateMachine = AccessTools.GetDeclaredFields(stateMachine.GetType())
                .FirstOrDefault(fi => fi.Name != parameterInfo.Name);

            if (fieldOnStateMachine is not null)
            {
                arguments.Add(fieldOnStateMachine.GetValue(stateMachine));
                continue;
            }

            if (parameterInfo.Name?.StartsWith("___") is not true)
            {
                throw new Exception("Could not find parameter to inject");
            }

            arguments.Add(AccessTools.DeclaredField(thisField.GetValue(stateMachine)?.GetType(), parameterInfo.Name[3..]).GetValue(thisField.GetValue(stateMachine)));
        }

        return (T?)Prefix.Invoke(stateMachine, [.. arguments]) ?? throw new Exception("Method did not return a task");
    }

    private void CreateHarmonyPatchIfNecessary()
    {
        if (PrefixMethods.ContainsKey(StateMachine))
        {
            return;
        }

        PrefixMethods[StateMachine] = [];

        TempoHarmony.Patch(StateMachine.DeclaredMethod("MoveNext"), new HarmonyMethod(TempoPrefixWrapper));
    }

    private void PatchPostfix()
    {
        
    }

    public static Dictionary<int, TaskAwaiter<bool>> TempoPrefixAwaiter { get; } = [];

    public static bool TempoPrefixWrapper(object __instance)
    {
        FieldInfo stateField = AccessTools.DeclaredField(__instance.GetType(), "<>1__state");
        int state = (int)(stateField.GetValue(__instance) ?? throw new Exception("Could not find state"));
        if (state == -1)
        {
            state = CheckOutState();
            TaskAwaiter<bool> awaiter = TempoPrefixWrapperAsync(__instance).GetAwaiter();
            TempoPrefixAwaiter[state] = awaiter;
            if (!awaiter.IsCompleted)
            {
                stateField.SetValue(__instance, state);
                AsyncTaskMethodBuilder builder = (AsyncTaskMethodBuilder?)AccessTools.DeclaredField(__instance.GetType(), "<>t__builder").GetValue(__instance) ?? throw new NoNullAllowedException();
                IAsyncStateMachine stateMachine = (IAsyncStateMachine)__instance;
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
                return false;
            }
        }

        if (TempoPrefixAwaiter.ContainsKey(state))
        {
            TaskAwaiter<bool> awaiter = TempoPrefixAwaiter[state];
            TempoPrefixAwaiter.Remove(state);
            bool result = awaiter.GetResult();
            if (!result)
            {
                throw new NotImplementedException("todo: Add a way to set the result of the task");
            }

            stateField.SetValue(__instance, -1);
        }

        return true;
    }

    private static int CheckOutState()
    {
        lock (TempoPrefixAwaiter)
        {
            int n;
            for (n = -10; TempoPrefixAwaiter.ContainsKey(n); --n) ;
            TempoPrefixAwaiter[n] = new TaskAwaiter<bool>();
            return n;
        }
    }

    public static async Task<bool> TempoPrefixWrapperAsync(object __instance)
    {
        bool isCancelled = true;
        foreach (PrefixDelegate prefixDelegate in PrefixMethods[__instance.GetType()])
        {
            switch (prefixDelegate)
            {
                case Func<object, Task<bool>> func:
                    isCancelled = isCancelled && await func(__instance);
                    break;
                case Func<object, Task> func1:
                    await func1(__instance);
                    break;
            }
        }

        return isCancelled;
    }
}

public readonly union PrefixDelegate(Func<object, Task<bool>>, Func<object, Task>);