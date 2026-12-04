using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace TempoLib.TempoLibCode;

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