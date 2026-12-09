using System.Reflection;
using System.Runtime.CompilerServices;

namespace TempoLib.TempoLibCode;

public static class MethodInfoExtensions
{
    extension(MethodBase methodInfo)
    {
        public bool HasStateMachine()
        {
            return methodInfo.GetStateMachine() is not null;
        }

        public Type StateMachineType()
        {
            return methodInfo.GetStateMachine() ?? throw new InvalidOperationException();
        }

        private Type? GetStateMachine()
        {
            return methodInfo.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
        }
    }
}