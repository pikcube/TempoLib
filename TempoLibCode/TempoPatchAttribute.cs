namespace TempoLib.TempoLibCode;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Delegate | AttributeTargets.Method)]
public class TempoPatchAttribute : Attribute
{
    internal Type? TargetType { get; }
    internal string? MethodName { get; }
    internal Type[]? ArgumentTypes { get; } 

    public TempoPatchAttribute()
    {
    }

    public TempoPatchAttribute(Type type, string name)
    {
        TargetType = type;
        MethodName = name;
    }

    public TempoPatchAttribute(Type type, string name, params Type[] argumentTypes)
    {
        TargetType = type;
        MethodName = name;
        ArgumentTypes = argumentTypes;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public class TempoPrefixAsyncAttribute : Attribute
{

}

[AttributeUsage(AttributeTargets.Method)]
public class TempoPostfixAsyncAttribute : Attribute
{

}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Delegate | AttributeTargets.Method)]
public class TempoPriorityAttribute(int priority = HarmonyLib.Priority.Normal) : Attribute
{
    internal int TempoPriorityValue = priority;
}