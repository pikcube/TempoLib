using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using System.Reflection;
using MegaCrit.Sts2.Core.Logging;

namespace TempoLib.TempoLibCode;

//You're recommended but not required to keep all your code in this package and all your assets in the TempoLib folder.
[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "TempoLib"; //At the moment, this is used only for the Logger and harmony names.

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } = new(ModId, LogType.Generic);
    public static Harmony HarmonyInstance { get; } = Tempo.TempoHarmony;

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