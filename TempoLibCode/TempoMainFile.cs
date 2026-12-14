using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace TempoLib.TempoLibCode;

//You're recommended but not required to keep all your code in this package and all your assets in the TempoLib folder.
[ModInitializer(nameof(Initialize))]
public partial class TempoMainFile : Node
{
    private static Harmony HarmonyInstance { get; } = Tempo.TempoHarmony;

    public static void Initialize()
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        HarmonyInstance.PatchAll(assembly);
    }
}