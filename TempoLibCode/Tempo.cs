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
            .Where(type => type.GetCustomAttributes<TempoPatchAttribute>().Any())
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
        List<MethodInfo> declaredMethods = type.GetDeclaredMethods();
        Func<MethodBase>? targetMethodFunc = declaredMethods.SingleOrDefault(mi => mi.Name == "TargetMethod")?.CreateDelegate<Func<MethodBase>>();
        Func<IEnumerable<MethodBase>>? targetMethodsFunc = declaredMethods.SingleOrDefault(mi => mi.Name == "TargetMethods")?.CreateDelegate<Func<IEnumerable<MethodBase>>>();

        foreach (MethodInfo method in declaredMethods.Where(method => method.IsStatic))
        {
            if (method.Name is "Prefix" or "PrefixAsync" ||
                method.GetCustomAttribute<TempoAsyncPrefixAttribute>() is not null)
            {
                TempoPatchAttribute attribute = TempoPatchAttribute.Combine([..method.GetCustomAttributes<TempoPatchAttribute>(),
                    ..type.GetCustomAttributes<TempoPatchAttribute>()]);

                TempoPriorityAttribute priorityAttribute = method.GetCustomAttribute<TempoPriorityAttribute>() ??
                                                            type.GetCustomAttribute<TempoPriorityAttribute>() ??
                                                            new TempoPriorityAttribute();

                if (attribute.TargetType is not null && attribute.MethodName is not null)
                {
                    MethodInfo targetMethod = attribute.TargetType.DeclaredMethod(attribute.MethodName, attribute.ArgumentTypes);
                    TempoPatchInfo tpi = GeneratePrefixInfo(type, targetMethod, method, priorityAttribute.TempoPriorityValue);
                    Patch(tpi);
                }

                if (targetMethodFunc is not null)
                {
                    MethodInfo targetMethod = (MethodInfo)targetMethodFunc();
                    TempoPatchInfo tpi = GeneratePrefixInfo(type, targetMethod, method, priorityAttribute.TempoPriorityValue);
                    Patch(tpi);
                }

                foreach (MethodInfo targetMethod in targetMethodsFunc?.Invoke().OfType<MethodInfo>() ?? [])
                {
                    TempoPatchInfo tpi = GeneratePrefixInfo(type, targetMethod, method, priorityAttribute.TempoPriorityValue);
                    Patch(tpi);
                }
            }
            else if (method.Name is "Postfix" or "PostfixAsync" ||
                     method.GetCustomAttribute<TempoAsyncPostfixAttribute>() is not null)
            {
                TempoPatchAttribute attribute = TempoPatchAttribute.Combine([..method.GetCustomAttributes<TempoPatchAttribute>(),
                    ..type.GetCustomAttributes<TempoPatchAttribute>()]);

                TempoPriorityAttribute priorityAttribute = method.GetCustomAttribute<TempoPriorityAttribute>() ??
                                                           type.GetCustomAttribute<TempoPriorityAttribute>() ??
                                                           new TempoPriorityAttribute();

                if (attribute.TargetType is not null && attribute.MethodName is not null)
                {
                    MethodInfo postfixMethod = attribute.TargetType.DeclaredMethod(attribute.MethodName, attribute.ArgumentTypes);
                    TempoPatchInfo tpi = GeneratePostfixInfo(type, postfixMethod, method, priorityAttribute.TempoPriorityValue);
                    Patch(tpi);
                }

                if (targetMethodFunc is not null)
                {
                    MethodInfo postfixMethod = (MethodInfo)targetMethodFunc();
                    TempoPatchInfo tpi = GeneratePostfixInfo(type, postfixMethod, method, priorityAttribute.TempoPriorityValue);
                    Patch(tpi);
                }

                foreach (MethodInfo postfixMethod in targetMethodsFunc?.Invoke().OfType<MethodInfo>() ?? [])
                {
                    TempoPatchInfo tpi = GeneratePostfixInfo(type, postfixMethod, method, priorityAttribute.TempoPriorityValue);
                    Patch(tpi);
                }
            }
        }
    }


    private static int GetPriority(Type type)
    {
        return type.GetCustomAttribute<TempoPriorityAttribute>()?.TempoPriorityValue ?? Priority.Normal;
    }

    private static TempoPatchInfo GeneratePrefixInfo(Type type, MethodInfo method, MethodInfo patchMethod, int priority)
    {
        Type returnType = method.ReturnType;
        if (!returnType.IsAssignableTo(typeof(Task)))
        {
            throw new Exception("Tempo patches can only patch async functions that return a Task.");
        }
        TempoPatchInfo tempoPatch = new(method, patchMethod, null, priority, type);
        return tempoPatch;

    }

    private static TempoPatchInfo GeneratePostfixInfo(Type type, MethodInfo method, MethodInfo patchMethod, int priority)
    {
        Type returnType = method.ReturnType;
        if (!returnType.IsAssignableTo(typeof(Task)))
        {
            throw new Exception("Tempo patches can only patch async functions that return a Task.");
        }
        TempoPatchInfo tempoPatch = new(method, null, patchMethod, priority, type);
        return tempoPatch;
    }
}