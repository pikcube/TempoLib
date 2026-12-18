using JetBrains.Annotations;

namespace TempoLib;

/// <summary>
/// Marks a class that defines a TempoPrefix or a TempoPostfix
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
[MeansImplicitUse(ImplicitUseKindFlags.Default, ImplicitUseTargetFlags.WithMembers)]
public class TempoPatchAttribute : Attribute
{
    internal Type? TargetType { get; }
    internal string? MethodName { get; }
    internal Type[]? ArgumentTypes { get; }

    /// <summary>
    /// Creates an attribute without explicitly specifying the target. Patching will defer to a defined Target Method function.
    /// </summary>
    public TempoPatchAttribute()
    {
    }

    /// <summary>
    /// Creates an attribute that specifies the exact target of the patch.
    /// </summary>
    /// <param name="type">The type we are patching.</param>
    /// <param name="name">The name of the method we are patching.</param>
    public TempoPatchAttribute(Type type, string name)
    {
        TargetType = type;
        MethodName = name;
    }

    /// <summary>
    /// Creates an attribute that specifies the exact target of the patch, with parameter types for disambiguation.
    /// </summary>
    /// <param name="type">The type we are patching.</param>
    /// <param name="name">The name of the method we are patching.</param>
    /// <param name="argumentTypes">The types of the arguments, used for disambuguation.</param>
    public TempoPatchAttribute(Type type, string name, params Type[] argumentTypes)
    {
        TargetType = type;
        MethodName = name;
        ArgumentTypes = argumentTypes;
    }
}

/// <summary>
/// Defines a prefix method. Tempo will automatically recognize methods named "Prefix" and "PrefixAsync" as prefix methods as well.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
[MeansImplicitUse(ImplicitUseKindFlags.Default, ImplicitUseTargetFlags.WithMembers)]
public class TempoAsyncPrefixAttribute : Attribute
{

}

/// <summary>
/// Defines a postfix method. Tempo will automatically recognize methods named "Postfix" and "PostfixAsync" as prefix methods as well.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
[MeansImplicitUse(ImplicitUseKindFlags.Default, ImplicitUseTargetFlags.WithMembers)]
public class TempoAsyncPostfixAttribute : Attribute
{

}

/// <summary>
/// Defines the reletive priority that a patch should run in (higher is sooner).
/// </summary>
/// <param name="priority">The priority of the patch.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Delegate | AttributeTargets.Method)]
public class TempoPriorityAttribute(int priority = HarmonyLib.Priority.Normal) : Attribute
{
    internal int TempoPriorityValue = priority;
}