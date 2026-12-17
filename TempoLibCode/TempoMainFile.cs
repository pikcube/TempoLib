using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace TempoLib.TempoLibCode;

/// <summary>
/// Mod initializer for Tempo
/// </summary>
[ModInitializer(nameof(Initialize))]
public partial class TempoMainFile : Node
{
    private static Harmony HarmonyInstance { get; } = Tempo.TempoHarmony;

    /// <summary>
    /// Patches Harmony to also register Tempo Patches
    /// </summary>
    public static void Initialize()
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        HarmonyInstance.PatchAll(assembly);
    }
}