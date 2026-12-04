using System.Reflection;
using HarmonyLib;

namespace TempoLib.TempoLibCode;

[HarmonyPatch(typeof(Harmony), nameof(Harmony.PatchAll), typeof(Assembly))]
public static class HarmonyPatchAllPatch
{
    public static void Postfix(Assembly assembly)
    {
        AccessTools.GetTypesFromAssembly(assembly).DoIf(type => type.GetCustomAttribute<TempoPatchAttribute>() is not null, Tempo.PatchType);
    }
}