namespace TempoLib.TempoLibCode;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Delegate | AttributeTargets.Method, AllowMultiple = false)]
public class TempoPatchAttribute : Attribute
{
    internal Type? TargetType { get; set; }
    internal string? MethodName { get; set; }
    internal Type[] ArgumentTypes { get; set; } = [];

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
public class TempoPrefixAsync : Attribute
{

}

[AttributeUsage(AttributeTargets.Method)]
public class TempoPostfixAsync : Attribute
{

}