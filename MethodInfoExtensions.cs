using System.Reflection;
using System.Runtime.CompilerServices;

namespace TempoLib;

/// <summary>
/// Methodbase extension methods for finding State Machines.
/// </summary>
public static class MethodInfoExtensions
{
    extension(MethodBase methodInfo)
    {
        /// <summary>
        /// Checks if a method has an async state machine type defined for it.
        /// </summary>
        /// <returns></returns>
        public bool HasStateMachine()
        {
            return methodInfo.GetStateMachine() is not null;
        }

        /// <summary>
        /// Gets the state machine type for the async method if it exists, throws otherwise.
        /// </summary>
        /// <returns>The <see cref="Type"/> that defines the state machine implementation of the method.</returns>
        /// <exception cref="InvalidOperationException">Thrown when this method doesn't have a state machine.</exception>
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