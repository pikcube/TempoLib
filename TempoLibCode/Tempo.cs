using HarmonyLib;
using System.Diagnostics;
using System.Reflection;

namespace TempoLib;

/// <summary>
/// Class for patching in Tempo.
/// </summary>
public class Tempo
{
    private Dictionary<string, Tempo> TempoInstances { get; } = [];

    /// <summary>
    /// Class for patching in Tempo.
    /// </summary>
    /// <param name="id">Your unique id</param>
    /// <exception cref="ArgumentException">Thrown if your id isn't unique.</exception>
    public Tempo(string id)
    {
        if (TempoInstances.TryAdd(id, this))
        {
            return;
        }

        throw new ArgumentException("Id must be unique across all tempo instances", nameof(id));
    }


    /// <summary>
    /// Dynamically find and patch all tempo patches in the assembly. This is invoked automatically when Harmony.PatchAll is invoked.
    /// </summary>
    /// <param name="assembly">The assembly we need to define patches on.</param>
    public void PatchAll(Assembly? assembly = null)
    {
        assembly ??= new StackTrace().GetFrame(1)?.GetMethod()?.ReflectedType?.Assembly ?? throw new Exception("Assembly not found");
        if (!AssembliesPatched.Add(assembly))
        {
            return;
        }

        AccessTools.GetTypesFromAssembly(assembly)
            .Where(type => type.GetCustomAttribute<TempoPatchAttribute>() is not null)
            .Do(PatchType);
    }

    /// <summary>
    /// Remove all tempo patches.
    /// </summary>
    /// <param name="id">When not null, specifies a specific instance of tempo whose patches to remove. When null, removes patches from all instances of tempo.</param>
    public void UnpatchAll(string? id = null)
    {
        if (id is not null)
        {
            TempoInstances[id].UnpatchAllInternal();
            return;
        }

        TempoPatchInfo.UnpatchAllInternal();

        foreach (Tempo tempo in TempoInstances.Values)
        {
            tempo.Patches.Clear();
        }
    }

    internal static Harmony TempoHarmony { get; } = new("TempoLib");

    private HashSet<Assembly> AssembliesPatched { get; } = []; 

    private List<TempoPatchInfo> Patches { get; } = [];

    private void UnpatchAllInternal()
    {
        TempoPatchInfo.UnpatchMany(Patches);
        Patches.Clear();
    }

    /// <summary>
    /// This method triggers patching based on a TempoPatchInfo. Similar to a Harmony Method.
    /// </summary>
    /// <param name="patchInfo">The patch information.</param>
    public void Patch(TempoPatchInfo patchInfo)
    {
        patchInfo.Patch();
        Patches.Add(patchInfo);
    }

    /// <summary>
    /// This method unpatches an existing temp patch based on the TempoPatchInfo. Similar to a Harmony Method.
    /// </summary>
    /// <param name="patchInfo">The patch information.</param>
    public void Unpatch(TempoPatchInfo patchInfo)
    {
        if (!Patches.Remove(patchInfo))
        {
            return;
        }

        patchInfo.Unpatch();
    }

    /// <summary>
    /// Patches a method based on the information provided in the <see cref="TempoPatchAttribute"/> defined on the class.
    /// </summary>
    /// <param name="type">The type where the patch is defined.</param>
    /// <exception cref="ArgumentException">Thrown if the type doesn't have a <see cref="TempoPatchAttribute"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown if TargetMethod or TargetMethods returns null.</exception>
    /// <exception cref="Exception">Thrown when a method is not found by Tempo.</exception>
    public void PatchType(Type type)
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

            Patch(tempoPatch);
        }
        MethodInfo? targetMethodFunc = type.DeclaredMethod("TargetMethod");
        if (targetMethodFunc is not null && targetMethodFunc.ReturnType.IsAssignableTo(typeof(MethodBase)))
        {
            TempoPatchInfo tempoPatch = GenerateTempoInfo(type, (MethodInfo?)targetMethodFunc.Invoke(null, null) ?? throw new InvalidOperationException(), priority);
            tempoPatch.Patch();
            Patch(tempoPatch);
        }

        MethodInfo? targetMethodsFunc = type.DeclaredMethod("TargetMethods");
        if (targetMethodsFunc is null || !targetMethodsFunc.ReturnType.IsAssignableTo(typeof(IEnumerable<MethodBase>)))
        {
            return;
        }

        IEnumerable<MethodBase> targets = (IEnumerable<MethodBase>?)targetMethodsFunc.Invoke(null, null) ?? throw new InvalidOperationException();
        foreach (TempoPatchInfo tempoPatchInfo in targets.OfType<MethodInfo>().Select(t => GenerateTempoInfo(type, t, priority)))
        {
            Patch(tempoPatchInfo);
        }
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
}