using System.Reflection;
using HarmonyLib;

namespace TempoLib;

[HarmonyPatch(typeof(Harmony), nameof(Harmony.PatchAll), typeof(Assembly))]
public static class HarmonyPatchAllPatch
{
    public static void Postfix(Assembly assembly)
    {
        Tempo.PatchAll(assembly);
    }
}