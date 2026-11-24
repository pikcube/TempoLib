using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using System.Reflection;
using BaseLib.Extensions;
using HttpClient = Godot.HttpClient;

namespace TempoLib.TempoLibCode;

//You're recommended but not required to keep all your code in this package and all your assets in the TempoLib folder.
[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "TempoLib"; //At the moment, this is used only for the Logger and harmony names.

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } = new(ModId, MegaCrit.Sts2.Core.Logging.LogType.Generic);

    public static void Initialize()
    {
        var assembly = Assembly.GetExecutingAssembly();

        //If you want to use scripts defined in your mod for Godot scenes, uncomment the following line.
        //Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(assembly);

        Harmony harmony = new(ModId);

        harmony.PatchAll(assembly);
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
            MethodInfo method = AccessTools.DeclaredMethod(tpa.TargetType, tpa.MethodName, tpa.ArgumentTypes);
            if (method is null)
            {
                throw new Exception("Method not found on type");
            }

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

        MethodInfo? prefix = type.GetDeclaredMethods().FirstOrDefault(m =>
            m.Name == "PrefixAsync" || m.GetCustomAttribute<TempoPrefixAsync>() is not null);

        MethodInfo? postfix = type.GetDeclaredMethods().FirstOrDefault(m =>
            m.Name == "PostfixAsync" || m.GetCustomAttribute<TempoPostfixAsync>() is not null);

        TempoInfo tempo = new(method, stateMachine, returnType, prefix, postfix);
        return tempo;
    }
}

public record TempoInfo(MethodInfo TargetMethod, Type StateMachine, Type ReturnType, MethodInfo? Prefix = null, MethodInfo? Postfix = null)
{
    private static Dictionary<MethodInfo, List<Func<Task>>> Postfixes { get; } = [];

    private static Harmony _harmony = new Harmony("Tempo-Patches");

    internal static bool IsTaskReturningMethod(MethodInfo method, Type returnType)
    {
        return (method.ReturnType == returnType && returnType.IsAssignableTo(typeof(Task))) || method.ReturnType == typeof(Task);
    }

    public void Patch()
    {
        if (Prefix is not null)
        {
            if (!IsTaskReturningMethod(Prefix, ReturnType))
            {
                throw new InvalidOperationException("Prefix must return either a Task");
            }
        }

        if (Postfix is not null)
        {
            if (!IsTaskReturningMethod(Postfix, ReturnType))
            {
                throw new InvalidOperationException("Postfix must return either a Task");
            }

            
        }
    }

}