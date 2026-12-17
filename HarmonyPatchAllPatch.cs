using System.Reflection;
using HarmonyLib;

namespace TempoLib;

[HarmonyPatch(typeof(Harmony), nameof(Harmony.PatchAll), typeof(Assembly))]
internal static class HarmonyPatchAllPatch
{
    internal static void Postfix(Assembly assembly)
    {
        Tempo.PatchAll(assembly);
    }
}