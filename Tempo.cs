using System.Reflection;
using HarmonyLib;

namespace TempoLib;

/// <summary>
/// Static methods for patching in Tempo.
/// </summary>
public static class Tempo
{
    internal static Harmony TempoHarmony { get; } = new("TempoLib");

    /// <summary>
    /// This method triggers patching based on a TempoPatchInfo. Similar to a Harmony Method.
    /// </summary>
    /// <param name="patchInfo"></param>
    public static void Patch(TempoPatchInfo patchInfo) => patchInfo.Patch();

    /// <summary>
    /// Patches a method based on the information provided in the <see cref="TempoPatchAttribute"/> defined on the class.
    /// </summary>
    /// <param name="type">The type where the patch is defined.</param>
    /// <exception cref="ArgumentException">Thrown if the type doesn't have a <see cref="TempoPatchAttribute"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown if TargetMethod or TargetMethods returns null.</exception>
    /// <exception cref="Exception">Thrown when a method is not found by Tempo.</exception>
    public static void PatchType(Type type)
    {
        TempoPatchAttribute tpa = type.GetCustomAttribute<TempoPatchAttribute>() ?? throw new ArgumentException("type is missing TempoPatchAttribute", nameof(type));

        int priority = GetPriority(type);

        if (tpa.TargetType is null != tpa.MethodName is null)
        {
            throw new Exception("Type and Method must both be set or both be null");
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

        TempoPatchInfo tempoPatch = new(method, prefix, postfix, priority, type);
        return tempoPatch;
    }

    /// <summary>
    /// Dynamically find and patch all tempo patches in the assembly. This is invoked automatically when Harmony.PatchAll is invoked.
    /// </summary>
    /// <param name="assembly">The assembly we need to define patches on.</param>
    public static void PatchAll(Assembly assembly)
    {
        AccessTools.GetTypesFromAssembly(assembly).DoIf(type => type.GetCustomAttribute<TempoPatchAttribute>() is not null, PatchType);
    }
}