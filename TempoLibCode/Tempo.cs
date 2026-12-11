using System.Reflection;
using HarmonyLib;

namespace TempoLib.TempoLibCode;

public static class Tempo
{
    internal static Harmony TempoHarmony { get; } = MainFile.HarmonyInstance;

    public static void Patch(TempoPatchInfo patchInfo) => patchInfo.Patch();

    public static void PatchType(Type type)
    {
        TempoPatchAttribute tpa = type.GetCustomAttribute<TempoPatchAttribute>() ?? throw new ArgumentException("type is missing TempoPatchAttribute", nameof(type));

        int priority = GetPriority(type);

        if (tpa.TargetType is null != tpa.MethodName is null)
        {
            throw new InvalidOperationException("Type and Method must both be set or both be null");
        }

        if (tpa.TargetType is not null && tpa.MethodName is not null)
        {
            MethodInfo method = AccessTools.DeclaredMethod(tpa.TargetType, tpa.MethodName, tpa.ArgumentTypes) ?? throw new Exception("Method not found on type");
            TempoPatchInfo tempoPatch = GenerateTempoInfo(type, method, priority);

            tempoPatch.Patch();
        }
        MethodInfo? targetMethodFunc = type.DeclaredMethod("TargetMethod");
        if (targetMethodFunc is not null && targetMethodFunc.ReturnType.IsAssignableTo(typeof(MethodBase)))
        {
            GenerateTempoInfo(type, (MethodInfo?)targetMethodFunc.Invoke(null, null) ?? throw new InvalidOperationException(), priority).Patch();
        }

        MethodInfo? targetMethodsFunc = type.DeclaredMethod("TargetMethods");
        if (targetMethodsFunc is null || !targetMethodsFunc.ReturnType.IsAssignableTo(typeof(IEnumerable<MethodBase>)))
        {
            return;
        }

        IEnumerable<MethodBase> targets = (IEnumerable<MethodBase>?)targetMethodsFunc.Invoke(null, null) ?? throw new InvalidOperationException();
        targets.OfType<MethodInfo>().Select(t => GenerateTempoInfo(type, t, priority)).Do(ti => ti.Patch());
    }

    private static int GetPriority(Type type)
    {
        return type.GetCustomAttribute<TempoPriorityAttribute>()?.TempoPriorityValue ?? Priority.Normal;
    }

    private static TempoPatchInfo GenerateTempoInfo(Type type, MethodInfo method, int priority)
    {
        Type returnType = method.ReturnType;

        if (!returnType.IsAssignableTo(typeof(Task)))
        {
            throw new Exception("Tempo patches can only patch async functions that return a Task.");
        }

        MethodInfo? prefix = type.GetDeclaredMethods().SingleOrDefault(m =>
            m.Name == "PrefixAsync" || m.Name == "Prefix" || m.GetCustomAttribute<TempoAsyncPrefixAttribute>() is not null);

        MethodInfo? postfix = type.GetDeclaredMethods().SingleOrDefault(m =>
            m.Name == "PostfixAsync" || m.Name == "Postfix" || m.GetCustomAttribute<TempoAsyncPostfixAttribute>() is not null);

        TempoPatchInfo tempoPatch = new(method, prefix, postfix, priority);
        return tempoPatch;
    }

    public static void PatchAll(Assembly assembly)
    {
        AccessTools.GetTypesFromAssembly(assembly).DoIf(type => type.GetCustomAttribute<TempoPatchAttribute>() is not null, Tempo.PatchType);
    }
}