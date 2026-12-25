using JetBrains.Annotations;

namespace TempoLib;

/// <summary>
/// Marks a class that defines a TempoPrefix or a TempoPostfix
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method, AllowMultiple = true)]
[MeansImplicitUse(ImplicitUseKindFlags.Default, ImplicitUseTargetFlags.WithMembers)]
public class TempoPatchAttribute : Attribute
{
    internal Type? TargetType { get; }
    internal string? MethodName { get; }
    internal Type[]? ArgumentTypes { get; }

    /// <summary>
    /// Creates an attribute without explicitly specifying the target.
    /// </summary>
    public TempoPatchAttribute()
    {
    }

    /// <summary>
    /// Creates an attribute that specifies the Type of the patch.
    /// </summary>
    /// <param name="type">The type we are patching.</param>
    public TempoPatchAttribute(Type type)
    {
        TargetType = type;
    }

    /// <summary>
    /// Creates an attribute that specifies the method to patch.
    /// </summary>
    /// <param name="name">The name of the method we are patching.</param>
    public TempoPatchAttribute(string name)
    {
        MethodName = name;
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

    /// <summary>
    /// Creates an attribute that specifies the parameter types for disambiguation.
    /// </summary>
    /// <param name="argumentTypes">The types of the arguments, used for disambuguation.</param>
    public TempoPatchAttribute(params Type[] argumentTypes)
    {
        ArgumentTypes = argumentTypes;
    }

    internal static TempoPatchAttribute Combine(params IEnumerable<TempoPatchAttribute> tempoPatchAttributes)
    { 
        Type? targetType = null;
        string? name = null;
        Type[]? argumentTypes = null;

        foreach (TempoPatchAttribute tpi in tempoPatchAttributes)
        {
            targetType ??= tpi.TargetType;
            name ??= tpi.MethodName;
            argumentTypes ??= tpi.ArgumentTypes;
        }

        return new TempoPatchAttribute(targetType!, name!, argumentTypes!);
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