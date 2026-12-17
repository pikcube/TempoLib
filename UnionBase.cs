#pragma warning disable IDE0130
namespace System.Runtime.CompilerServices
#pragma warning restore IDE0130
{
    /// <summary>
    /// Required for unions
    /// </summary>
    public interface IUnion
    {
        /// <summary>
        /// The value in the union
        /// </summary>
        object? Value { get; }
    }

    /// <summary>
    /// Defines a union attribute
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
    public sealed class UnionAttribute : Attribute
    {
    }
}