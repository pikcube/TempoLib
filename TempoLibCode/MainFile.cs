using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using System.Reflection;
using BaseLib.Extensions;
using MegaCrit.Sts2.Core.Logging;
using System.Runtime.CompilerServices;
using System.Reflection.Emit;

namespace TempoLib.TempoLibCode;

//You're recommended but not required to keep all your code in this package and all your assets in the TempoLib folder.
[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "TempoLib"; //At the moment, this is used only for the Logger and harmony names.

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } = new(ModId, LogType.Generic);
    public static Harmony HarmonyInstance { get; } = new(ModId);

    public static void Initialize()
    {
        MegaCrit.Sts2.Core.Logging.Logger.GlobalLogLevel = LogLevel.VeryDebug;
        foreach (LogType type in MegaCrit.Sts2.Core.Logging.Logger.logLevelTypeMap.Keys.ToArray())
        {
            MegaCrit.Sts2.Core.Logging.Logger.logLevelTypeMap[type] = LogLevel.VeryDebug;
        }
        Assembly assembly = Assembly.GetExecutingAssembly();
        HarmonyInstance.PatchAll(assembly);
    }
}

[HarmonyPatch(typeof(Harmony), nameof(Harmony.PatchAll), typeof(Assembly))]
public static class HarmonyPatchAllPatch
{
    public static void Postfix(Assembly assembly)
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

public static class MethodInfoExtensions
{
    extension(MethodBase methodInfo)
    {
        public Type StateMachineType()
        {
            return (methodInfo.GetCustomAttribute<AsyncStateMachineAttribute>() ?? 
                    throw new ArgumentException($"MethodInfo {methodInfo.FullDescription()} is not an async method")).StateMachineType;
        }
    }
}