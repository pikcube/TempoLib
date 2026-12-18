using System.Data;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace TempoLib;

/// <summary>
/// Defines additional metadata for manual patching. Prefer to use the <see cref="TempoPatchAttribute"/>
/// </summary>
public class TempoPatchInfo
{
    /// <summary>
    /// Initializes all info needed for a Tempo Patch
    /// </summary>
    /// <param name="targetMethod">The method we are targeting.</param>
    /// <param name="prefix">A method to run before if it exists.</param>
    /// <param name="postfix">A method to run after if it exists.</param>
    /// <param name="priority">The priority of the patch.</param>
    public TempoPatchInfo(MethodInfo targetMethod, MethodInfo? prefix = null, MethodInfo? postfix = null,
        int priority = Priority.Normal) : this(targetMethod, prefix, postfix, priority, null)
    {
    }

    internal TempoPatchInfo(MethodInfo targetMethod, MethodInfo? prefix, MethodInfo? postfix,
        int priority, Type? type)
    {
        TargetMethod = targetMethod;
        Prefix = prefix;
        Postfix = postfix;
        TempoPatchPriority = priority;
        PatchDeclaringType = type;
        _ = ReservedTempoState9;
        _ = ReservedTempoState8;
        _ = ExecutingTempoPrefixesState;
        _ = ReservedTempoState6;
        _ = ReservedTempoState5;
    }

    private const int ReservedTempoState9 = -9;
    private const int ReservedTempoState8 = -8;
    private const int ExecutingTempoPrefixesState = -7;
    private const int ReservedTempoState6 = -6;
    private const int ReservedTempoState5 = -5;

    private Type? PatchDeclaringType { get; }
    private MethodInfo TargetMethod { get; }
    private MethodInfo? Prefix { get; }
    private MethodInfo? Postfix { get; }
    private int TempoPatchPriority { get; }
    private delegate void ValueRefWriter<TState>(ref TState asyncStateMachine, FieldInfo field, object value);
    private static Dictionary<MethodInfo, List<TempoPatchInfo>> PrefixMethods { get; } = [];
    private static Dictionary<MethodInfo, List<TempoPatchInfo>> PostfixMethods { get; } = [];
    private static Dictionary<int, TaskAwaiter<(ITempoReturn, object[])>> TempoPrefixAwaiter { get; } = [];
    private static Dictionary<MethodInfo, string[]> ParameterBusSchedule { get; } = [];
    private static Dictionary<MethodInfo, object[]> ParameterBusStation { get; } = [];
    private static Dictionary<Type, MethodInfo> TargetMethodLookup { get; } = [];

    /// <summary>
    /// Adds the prefix and postfixes to the list of methods tempo needs to invoke.
    /// </summary>
    internal void Patch()
    {
        if (Prefix is not null)
        {
            PatchPrefix();
        }

        if (Postfix is not null)
        {
            PatchPostfix();
        }
    }

    /// <summary>
    /// Tells Tempo to not invoke your methods.
    /// </summary>
    internal void Unpatch()
    {
        if (Prefix is not null && PrefixMethods.TryGetValue(TargetMethod, out List<TempoPatchInfo>? prefixValues))
        {
            prefixValues.Remove(this);
        }

        if (Postfix is not null && PostfixMethods.TryGetValue(TargetMethod, out List<TempoPatchInfo>? postfixValues))
        {
            postfixValues.Remove(this);
        }
    }

    internal static void UnpatchMany(IEnumerable<TempoPatchInfo> patches)
    {
        foreach (IGrouping<MethodInfo, TempoPatchInfo> group in patches.GroupBy(pi => pi.TargetMethod))
        {
            if(PrefixMethods.TryGetValue(group.Key, out List<TempoPatchInfo>? prefixValues))
            {
                prefixValues.RemoveAll(tpi => group.Contains(tpi));
            }

            if (PostfixMethods.TryGetValue(group.Key, out List<TempoPatchInfo>? postfixValues))
            {
                postfixValues.RemoveAll(tpi => group.Contains(tpi));
            }
        }
    }

    internal static void UnpatchAllInternal()
    {
        foreach (KeyValuePair<MethodInfo, List<TempoPatchInfo>> prefixes in PrefixMethods)
        {
            prefixes.Value.Clear();
        }

        foreach (KeyValuePair<MethodInfo, List<TempoPatchInfo>> postfixes in PostfixMethods)
        {
            postfixes.Value.Clear();
        }
    }

    private void PatchPrefix()
    {
        CreateHarmonyPrefixPatchIfNecessary();
        if (PatchDeclaringType is not null)
        {
            PrefixMethods[TargetMethod].RemoveAll(ti => ti.PatchDeclaringType == PatchDeclaringType);
        }
        TestArguments(Prefix!.GetParameters(), ParameterBusSchedule[TargetMethod], false);
        PrefixMethods[TargetMethod].Add(this);
        _ = GeneratePrefixDelegate();
    }

    private void PatchPostfix()
    {
        CreateHarmonyPostfixPatchIfNecessary();
        PostfixMethods[TargetMethod].Add(this);
        TestArguments(Postfix!.GetParameters(), ParameterBusSchedule[TargetMethod], TargetMethod.ReturnType.GenericTypeArguments.Length != 0);
        if (TargetMethod.ReturnType == typeof(Task))
        {
            _ = GeneratePostfixVoidDelegate();
        }
        else
        {
            _ = typeof(TempoPatchInfo).DeclaredMethod(nameof(GeneratePostfixValueDelegate))
                .MakeGenericMethod(TargetMethod.ReturnType.GetGenericArguments()).Invoke(this, null);
        }
    }

    private void CreateHarmonyPrefixPatchIfNecessary()
    {
        if (PrefixMethods.ContainsKey(TargetMethod))
        {
            return;
        }

        PrefixMethods[TargetMethod] = [];

        ParameterBusSchedule[TargetMethod] = [.. TargetMethod.GetParameters().Select(pi => pi.Name ?? string.Empty)];

        if (TargetMethod.HasStateMachine())
        {
            CreateHarmonyStateMachinePrefix();
        }
        else
        {
            CreateHarmonyTaskReplacerPatch();
        }
    }

    private void CreateHarmonyTaskReplacerPatch()
    {
        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo prefixMethod = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixBulldozerVoid));
            Tempo.TempoHarmony.Patch(TargetMethod, new HarmonyMethod(prefixMethod, priority: Priority.Last));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPrefixBulldozerValue)).MakeGenericMethod(generics.Single());
            Tempo.TempoHarmony.Patch(TargetMethod, new HarmonyMethod(method, priority: Priority.Last));
        }
    }

    private void CreateHarmonyStateMachinePrefix()
    {
        Type stateMachineType = TargetMethod.StateMachineType();

        if (IsParameterBusRequired(TargetMethod, stateMachineType))
        {
            Tempo.TempoHarmony.Patch(TargetMethod, new HarmonyMethod(BusParametersForAsyncPrefix, priority: Priority.Last));
        }

        TargetMethodLookup[stateMachineType] = TargetMethod;


        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo prefixMethod = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), stateMachineType.IsStruct() ? nameof(TempoPrefixWrapperVoidForStruct) : nameof(TempoPrefixWrapperVoidForClass)).MakeGenericMethod(stateMachineType);
            Tempo.TempoHarmony.Patch(stateMachineType.DeclaredMethod("MoveNext"), new HarmonyMethod(prefixMethod, priority: Priority.First));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), stateMachineType.IsStruct() ? nameof(TempoPrefixWrapperValueForStruct) : nameof(TempoPrefixWrapperValueForClass))
                .MakeGenericMethod(stateMachineType, generics.Single());

            Tempo.TempoHarmony.Patch(stateMachineType.DeclaredMethod("MoveNext"), new HarmonyMethod(method, priority: Priority.First));
        }
    }

    private void CreateHarmonyPostfixPatchIfNecessary()
    {
        if (PostfixMethods.ContainsKey(TargetMethod))
        {
            return;
        }

        PostfixMethods[TargetMethod] = [];

        ParameterBusSchedule[TargetMethod] = [.. TargetMethod.GetParameters().Select(pi => pi.Name ?? string.Empty)];

        if (TargetMethod.ReturnType == typeof(Task))
        {
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPostfixWrapperVoid));
            Tempo.TempoHarmony.Patch(TargetMethod, postfix: new HarmonyMethod(method, priority: Priority.First));
        }
        else
        {
            Type[] generics = TargetMethod.ReturnType.GetGenericArguments();
            MethodInfo method = AccessTools.DeclaredMethod(typeof(TempoPatchInfo), nameof(TempoPostfixWrapperValue))
                .MakeGenericMethod(generics.Single());

            Tempo.TempoHarmony.Patch(TargetMethod, postfix: new HarmonyMethod(method, priority: Priority.First));
        }
    }

    private static void TestArguments(ParameterInfo[] parameters, string[] busNames, bool isPostfixWithReturn)
    {
        foreach (string patchParameterName in parameters.Select(pi => pi.Name ?? ""))
        {
            switch (patchParameterName)
            {
                case "__result" when !isPostfixWithReturn:
                    throw new Exception("Can't inject the result into a postfix without a return value");
                case "__instance":
                case "__args":
                case "__result":
                    continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);

            if (indexOnBus != -1)
            {
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }
        }
    }

    private PrefixDelegate GeneratePrefixDelegate()
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        if (Prefix.ReturnType == typeof(void))
        {
            return (TempoVoidPrefix)GenerateMappedPrefixDelegate;
        }

        if (Prefix.ReturnType.IsAssignableTo(typeof(ITempoReturn)))
        {
            return (TempoReturnPrefix)GenerateMappedPrefixDelegate<ITempoReturn>;
        }

        if (Prefix.ReturnType.IsGenericType && Prefix.ReturnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type taskGenericParameter = Prefix.ReturnType.GenericTypeArguments.SingleOrDefault() ?? throw new Exception("Prefix must return void, ITempoReturn, Task, or Task<ITempoReturn>");
            if (taskGenericParameter == typeof(ITempoReturn) || taskGenericParameter.IsAssignableTo(typeof(ITempoReturn)))
            {
                return (TempoTaskReturnPrefixAsync)GenerateMappedAsyncPrefixDelegateAsync<ITempoReturn>;
            }

            throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
        }

        if (Prefix.ReturnType == typeof(Task))
        {
            return (TempoTaskPrefixAsync)GenerateMappedAsyncPrefixDelegateAsync;
        }

        throw new Exception("Prefix must return either a Task or a Task<ITempoReturn>");
    }

    private PostfixVoidDelegate GeneratePostfixVoidDelegate()
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        if (Postfix.ReturnType == typeof(void))
        {
            return (TempoVoidPostfix)GenerateMappedPostfixDelegate;
        }
        
        if (Postfix.ReturnType == typeof(Task))
        {
            return (TempoTaskPostfix)GenerateTaskMappedPostfixDelegate;
        }

        throw new Exception("Postfix must return void or a Task");
    }

    private PostfixValueDelegate<TResult> GeneratePostfixValueDelegate<TResult>()
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        if (Postfix.ReturnType == typeof(void) || Postfix.ReturnType.IsAssignableTo(typeof(TResult)))
        {
            return (TempoResultPostfix<TResult>)GenerateResultMappedPostfixDelegate;
        }

        if (Postfix.ReturnType == typeof(Task<TResult>) || Postfix.ReturnType == typeof(Task))
        {
            return (TempoTaskResultPostfix<TResult>)GenerateTaskResultMappedPostfixDelegate;
        }

        throw new Exception("Postfix must return void, T, Task, or Task<T>");
    }

    private void GenerateMappedPostfixDelegate(object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix<object>(null!, busNames, busValues, instance, Postfix.GetParameters(), true)
        ];

        Postfix.Invoke(null, arguments);
    }

    private Task GenerateTaskMappedPostfixDelegate(object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix<object>(null!, busNames, busValues, instance, Postfix.GetParameters(), true)
        ];

        return (Task)Postfix.Invoke(null, arguments)!;
    }

    private TResult GenerateResultMappedPostfixDelegate<TResult>(TResult result, object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix(result, busNames, busValues, instance, Postfix.GetParameters())
        ];

        if (Postfix.ReturnType == typeof(void))
        {
            Postfix.Invoke(null, arguments);
            result = GetResult(Postfix.GetParameters(), arguments, result);
        }
        else
        {
            result = (TResult)Postfix.Invoke(null, arguments)!;
        }

        return result;
    }

    private async Task<TResult> GenerateTaskResultMappedPostfixDelegate<TResult>(TResult result, object? instance, string[] busNames, object[] busValues)
    {
        if (Postfix is null)
        {
            throw new InvalidOperationException("Postfix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPostfix(result, busNames, busValues, instance, Postfix.GetParameters())
        ];

        if (Postfix.ReturnType == typeof(Task))
        {
            await (Task)Postfix.Invoke(null, arguments)!;
            result = GetResult(Postfix.GetParameters(), arguments, result);
        }
        else
        {
            result = await (Task<TResult>)Postfix.Invoke(null, arguments)!;
        }

        return result;
    }

    private static TResult GetResult<TResult>(ParameterInfo[] parameters, object?[] arguments, TResult result)
    {
        foreach ((object? value, ParameterInfo parameter) in arguments.Zip(parameters))
        {
            if (parameter.ParameterType.IsByRef && parameter.Name == "__result")
            {
                result = (TResult)value!;
            }
            else if (value is TempoRef<TResult> tr && parameter.Name == "__result")
            {
                result = tr.Value;
            }
        }

        return result;
    }

    private List<object?> GenerateArgumentsForPostfix<T>(T result, string[] busNames, object[] busValues, object? instance, ParameterInfo[] parameters, bool isVoid = false)
    {
        List<object?> arguments = [];
        foreach (ParameterInfo pi in parameters)
        {
            string patchParameterName = pi.Name ?? string.Empty;
            switch (patchParameterName)
            {
                case "__args":
                    arguments.Add(GenerateArgumentsForPostfix(result, busNames, busValues, instance, TargetMethod.GetParameters(), isVoid).Cast<object>().ToArray());
                    continue;
                case "__instance":
                    arguments.Add(instance);
                    continue;
                case "__result" when isVoid:
                    throw new InvalidOperationException();
                case "__result" when pi.ParameterType == typeof(TempoRef<T>):
                    arguments.Add(new TempoRef<T>(result));
                    continue;
                case "__result":
                    arguments.Add(result);
                    continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);

            if (indexOnBus != -1)
            {
                if (pi.ParameterType.IsAssignableTo(typeof(ITempoRef)))
                {
                    arguments.Add(typeof(TempoRef<>)
                        .MakeGenericType(pi.ParameterType.GenericTypeArguments)
                        .DeclaredConstructor(pi.ParameterType.GenericTypeArguments)
                        .Invoke([busValues[indexOnBus]]));
                }
                else
                {
                    arguments.Add(busValues[indexOnBus]);
                }
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }

            arguments.Add(AccessTools.DeclaredField(TargetMethod.DeclaringType, nameOnBus[3..]).GetValue(instance));
        }

        return arguments;
    }

    private void GenerateMappedPrefixDelegate(object? instance, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPrefix(busNames, busValues, instance, Prefix.GetParameters())
        ];

        Prefix.Invoke(null, arguments);
        WriteBackRefs(Prefix.GetParameters(), arguments, busNames, busValues);
    }

    private T GenerateMappedPrefixDelegate<T>(object? instance, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments = [.. GenerateArgumentsForPrefix(busNames, busValues, instance, Prefix.GetParameters())];

        T result = (T)Prefix.Invoke(null, arguments)! ?? throw new NoNullAllowedException("Method must return a valid type");

        WriteBackRefs(Prefix.GetParameters(), arguments, busNames, busValues);
        return result;
    }

    private async Task GenerateMappedAsyncPrefixDelegateAsync(object? instance, string[] busNames, object[] busValues)
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments =
        [
            .. GenerateArgumentsForPrefix(busNames, busValues, instance, Prefix.GetParameters())
        ];

        await (Task)Prefix.Invoke(null, arguments)!;
        WriteBackRefs(Prefix.GetParameters(), arguments, busNames, busValues);
    }

    private async Task<T> GenerateMappedAsyncPrefixDelegateAsync<T>(object? instance, string[] busNames, object[] busValues) where T : ITempoReturn
    {
        if (Prefix is null)
        {
            throw new InvalidOperationException("Prefix can't be null when generating delegate");
        }

        object?[] arguments = [.. GenerateArgumentsForPrefix(busNames, busValues, instance, Prefix.GetParameters())];

        T result = await (Task<T>)Prefix.Invoke(null, arguments)! ?? throw new NoNullAllowedException("Method must return a valid type");

        WriteBackRefs(Prefix.GetParameters(), arguments, busNames, busValues);

        return result;
    }


    //When you come back in the future wondering why this works, we prepare the bus values inside the wrapper so there's no longer any state machine access in this method
    private List<object?> GenerateArgumentsForPrefix(string[] busNames, object[] busValues, object? instance, ParameterInfo[] parameters)
    {
        List<object?> arguments = [];
        foreach (ParameterInfo pi in parameters)
        {
            string patchParameterName = pi.Name ?? string.Empty;
            switch (patchParameterName)
            {
                case "__args":
                    arguments.Add(GenerateArgumentsForPrefix(busNames, busValues, instance, TargetMethod.GetParameters()).Cast<object>().ToArray());
                    continue;
                case "__instance":
                    arguments.Add(instance);
                    continue;
            }

            GetParameterInfo(patchParameterName, busNames, out int indexOnBus, out string nameOnBus);
            
            if (indexOnBus != -1)
            {
                if (pi.ParameterType.IsAssignableTo(typeof(ITempoRef)))
                { 
                    arguments.Add(typeof(TempoRef<>)
                        .MakeGenericType(pi.ParameterType.GenericTypeArguments)
                        .DeclaredConstructor(pi.ParameterType.GenericTypeArguments)
                        .Invoke([busValues[indexOnBus]]));
                }
                else
                {
                    arguments.Add(busValues[indexOnBus]);
                }
                continue;
            }

            if (!nameOnBus.StartsWith("___"))
            {
                throw new Exception("Could not find parameter to inject");
            }

            arguments.Add(AccessTools.DeclaredField(TargetMethod.DeclaringType, nameOnBus[3..]).GetValue(instance));
        }

        return arguments;
    }

    private static void WriteBackRefs(ParameterInfo[] prefixParams, object?[] arguments, string[] busNames, object[] busValues)
    {
        foreach ((object? value, ParameterInfo parameter) in arguments.Zip(prefixParams))
        {
            if (parameter.ParameterType.IsByRef)
            {
                GetParameterInfo(parameter.Name!, busNames, out int indexOnBus, out string _);
                busValues[indexOnBus] = value!;
                continue;
            }

            switch (value)
            {
                case ITempoRef tr:
                    GetParameterInfo(parameter.Name!, busNames, out int indexOnBus, out string _);
                    busValues[indexOnBus] = tr.CurrentValue!;
                    continue;
                case object?[] allArgs when parameter.Name == "__args":
                {
                    if (allArgs.Length != busValues.Length)
                    {
                        throw new BusMismatchException();
                    }

                    for (int n = 0; n < busValues.Length; ++n)
                    {
                        busValues[n] = allArgs[n]!;
                    }
                    continue;
                }
            }
        }
    }

    private static void GetParameterInfo(string patchParameterName, string[] busNames, out int busIndex, out string busName)
    {
        if (TryGetIndexFromInjection(patchParameterName, out busIndex))
        {
            busName = busNames[busIndex];
            return;
        }

        busName = patchParameterName;
        busIndex = busNames.IndexOf(patchParameterName);
    }

    private static bool TryGetIndexFromInjection(string input, out int value)
    {
        value = -1;
        return input.Length >= 3 && input[..2] == "__" && int.TryParse(input[2..], out value);
    }

    private static object[] PrepareValueBus<T>(string[] names, ref T asyncStateMachine, MethodInfo originalMethod) where T : IAsyncStateMachine
    {
        //If the target method doesn't store every parameter on its state machine, we have to capture them in a prefix of the original
        //This method will both fetch those values and remove them from the relevant dictionary to avoid memory leaks
        if (ParameterBusStation.Remove(originalMethod, out object[]? bus))
        {
            return bus;
        }

        //If we didn't bus the values from the prefix, we'll need to load up a bus array ourselves using field access
        object[] vals = new object[names.Length];

        for (int n = 0; n < names.Length; ++n)
        {
            //As I'm sure you are aware, passing asyncStateMachine will result in a copy being created and members being accessed off the copy
            //However, we have to rely on manual write backs anyways so this doesn't matter as long as there's not a performance impact
            //...if there is, I guess we can swap this for StructFieldAccess, but that means another class / value copy and I hate that
            vals[n] = AccessTools.DeclaredField(typeof(T), names[n]).GetValue(asyncStateMachine)!;
        }

        return vals;
    }

    //This is a dynamically applied prefix that we use to capture the args of a method and store them in a dictionary
    //We only do this if there's an argument that isn't stored on the state machine, since we can otherwise just pull the values off the stored fields
    private static void BusParametersForAsyncPrefix(MethodInfo __originalMethod, object[] __args)
    {
        ParameterBusStation[__originalMethod] = __args;
    }

    //This function quickly checks if we need to apply the above patch by matching fields on the state machine to argument names
    private static bool IsParameterBusRequired(MethodInfo targetMethod, Type stateMachineType)
    {
        List<string> fieldNames = stateMachineType.GetFieldNames();
        foreach (ParameterInfo pi in targetMethod.GetParameters())
        {
            if (pi.Name is null)
            {
                continue;
            }
            if (fieldNames.Contains(pi.Name))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    //For non state machine task methods, our only option is to replace the task outright, so that's what we do
    //This has the lowest patch priority in the hopes of not breaking existing harmony patches
    private static bool TempoPrefixBulldozerVoid(ref Task __result, MethodInfo __originalMethod, object __instance, object[] __args)
    {
        __result = TempoReplacement(__originalMethod, __instance, __args);
        return false;
    }

    //Welcome to hell. C# doesn't have the ability to invoke a generic method without passing a type parameter,
    //so we need a copy that can handle Task<T> instead of Task. Get used to this, this isn't the only case of a method copy
    private static bool TempoPrefixBulldozerValue<T>(ref Task<T> __result, MethodInfo __originalMethod, object __instance, object[] __args)
    {
        __result = TempoReplacement<T>(__originalMethod, __instance, __args);
        return false;
    }

    private static async Task TempoReplacement(MethodInfo __originalMethod, object __instance, object[] __args)
    {
        //First we need to call the wrapper we wrote for invoking prefixes. We don't need to return the __args array since there's no state machine to perform a writeback to
        (ITempoReturn result, object[] _) = await TempoPrefixWrapperAsync(__instance, ParameterBusSchedule[__originalMethod], __args, TempoReturn.Continue(), __originalMethod);

        //If this isn't a continuation, we can just exit, since we aren't supposed to invoke the original
        if (!result.IsContinuation)
        {
            return;
        }

        //We need to invoke the original, so we'll be using a reverse patch (almost wrote a whole mod without one of these)
        //The first thing we need is to get a stub that matches the signature of our original method, since Harmony needs a valid method stub to overwrite
        MethodInfo stubMatchingOriginal = GetMatchingStubToPatch(__originalMethod);

        //Next we instruct harmony to overwrite our stub with the original method body
        //We want to create a snapshot patch so any transpilers are preserved
        HarmonyMethod harmonyStandin = new(stubMatchingOriginal)
        {
            reversePatchType = HarmonyReversePatchType.Snapshot
        };

        //Since we are patching a dynamic method, we aren't cacheing this patch to save working memory. This will be elegible for GC as soon as this
        //async method finishes if we don't cache it. It also means I don't have to worry about keeping my copy up to date if new transpilers are added after
        //I generate my clone, which is nice.
        MethodInfo orignalMethodClone = Harmony.ReversePatch(__originalMethod, harmonyStandin);

        //Fun fact, instance methods are just static methods where parameter 0 is predefined as `this`, so both cases are going to be static invocations
        if (__originalMethod.IsStatic)
        {
            await (Task)orignalMethodClone.Invoke(null, __args)!;
        }
        else
        {
            await (Task)orignalMethodClone.Invoke(null, [__instance, .. __args])!;
        }
    }

    //And we need a copy that can handle wrapping a return value
    private static async Task<T> TempoReplacement<T>(MethodInfo __originalMethod, object __instance, object[] __args)
    {
        (ITempoReturn result, object[] _) = await TempoPrefixWrapperAsync(__instance, ParameterBusSchedule[__originalMethod], __args, TempoReturn<T>.Continue(), __originalMethod);

        if (!result.IsContinuation)
        {
            return TempoReturn<T>.FromITempoReturn(result).Value!;
        }

        MethodInfo stubMatchingOriginal = GetMatchingStubToPatch(__originalMethod);
        HarmonyMethod harmonyStandin = new(stubMatchingOriginal)
        {
            reversePatchType = HarmonyReversePatchType.Snapshot
        };
        MethodInfo orignalMethodClone = Harmony.ReversePatch(__originalMethod, harmonyStandin);
        if (__originalMethod.IsStatic)
        {
            return await (Task<T>)orignalMethodClone.Invoke(null, __args)!;
        }

        return await (Task<T>)orignalMethodClone.Invoke(null, [__instance, .. __args])!;
    }


    private static MethodInfo GetMatchingStubToPatch(MethodInfo methodInfo)
    {
        Type[] genericTypes = [.. GetTypesForStub(methodInfo)];
        return AccessTools.DeclaredMethod(typeof(ReversePatchDepot), $"Target{genericTypes.Length - 1}").MakeGenericMethod(genericTypes);
    }

    //This is only a method to handle not prepending the declaring type if the method is static
    private static IEnumerable<Type> GetTypesForStub(MethodInfo methodInfo)
    {
        yield return methodInfo.ReturnType;
        if (!methodInfo.IsStatic)
        {
            yield return methodInfo.DeclaringType!;
        }

        foreach (ParameterInfo pi in methodInfo.GetParameters())
        {
            yield return pi.ParameterType;
        }
    }

    //This function actually invokes all the prefix methods in order of priority
    private static async Task<(ITempoReturn, object[])> TempoPrefixWrapperAsync(object instance, string[] busNames, object[] busValues, ITempoReturn isContinue, MethodInfo originalMethod)
    {
        foreach (TempoPatchInfo ti in PrefixMethods[originalMethod]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            PrefixDelegate prefixDelegate = ti.GeneratePrefixDelegate();
            switch (prefixDelegate)
            {
                case TempoReturnPrefix tempoReturnPrefix:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = tempoReturnPrefix(instance, busNames, busValues);
                    }
                    break;
                case TempoTaskReturnPrefixAsync tempoTaskReturnPrefixAsync:
                    if (isContinue.IsContinuation)
                    {
                        isContinue = await tempoTaskReturnPrefixAsync(instance, busNames, busValues);
                    }
                    break;
                case TempoVoidPrefix tempoVoidPrefix:
                    tempoVoidPrefix(instance, busNames, busValues);
                    break;
                case TempoTaskPrefixAsync tempoTaskPrefixAsync:
                    await tempoTaskPrefixAsync(instance, busNames, busValues);
                    break;
            }
        }
        return (isContinue, busValues);
    }

    private static async Task TempoPostfixWrapperVoid(Task __result, object __instance, object[] __args, MethodInfo __originalMethod)
    {
        await __result;
        string[] names = ParameterBusSchedule[__originalMethod];
        foreach (TempoPatchInfo ti in PostfixMethods[__originalMethod]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            PostfixVoidDelegate postfixDelegate = ti.GeneratePostfixVoidDelegate();
            switch (postfixDelegate)
            {
                case TempoTaskPostfix tempoTaskPostfix:
                    await tempoTaskPostfix(__instance, names, __args);
                    break;
                case TempoVoidPostfix tempoVoidPostfix:
                    tempoVoidPostfix(__instance, names, __args);
                    break;
            }
        }
    }

    private static async Task<TResult> TempoPostfixWrapperValue<TResult>(Task<TResult> __result, object __instance, object[] __args, MethodInfo __originalMethod)
    {
        TResult result = await __result;
        string[] names = ParameterBusSchedule[__originalMethod];
        foreach (TempoPatchInfo ti in PostfixMethods[__originalMethod]
                     .OrderByDescending(ti => ti.TempoPatchPriority))
        {
            PostfixValueDelegate<TResult> postfixValueDelegate = ti.GeneratePostfixValueDelegate<TResult>();
            switch (postfixValueDelegate)
            {
                case TempoResultPostfix<TResult> tempoResultPostfix:
                    result = tempoResultPostfix(result, __instance, names, __args);
                    break;
                case TempoTaskResultPostfix<TResult> tempoTaskResultPostfix:
                    result = await tempoTaskResultPostfix(result, __instance, names, __args);
                    break;
            }
        }

        return result;
    }

    private static bool TempoPrefixWrapperVoidForStruct<T>(ref T __instance) where T : struct, IAsyncStateMachine
    {
        MethodInfo originalMethod = TargetMethodLookup[typeof(T)];
        ref int state = ref AccessTools.StructFieldRefAccess<T, int>(ref __instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[originalMethod];
            object[] values = PrepareValueBus(names, ref __instance, originalMethod);
            if (AccessTools.GetDeclaredFields(typeof(T)).Any(fi => fi.Name == "<>4__this"))
            {
                ref object instance = ref AccessTools.StructFieldRefAccess<T, object>(ref __instance, "<>4__this");
                awaiter = TempoPrefixWrapperAsync(instance, names, values, TempoReturn.Continue(), originalMethod).GetAwaiter();
            }
            else
            {
                awaiter = TempoPrefixWrapperAsync(null!, names, values, TempoReturn.Continue(), originalMethod).GetAwaiter();
            }
            
            if (!awaiter.IsCompleted)
            {
                TempoPrefixAwaiter[__instance.GetHashCode()] = awaiter;
                ref AsyncTaskMethodBuilder builder = ref AccessTools.StructFieldRefAccess<T, AsyncTaskMethodBuilder>(ref __instance, "<>t__builder");
                builder.AwaitOnCompleted(ref awaiter, ref __instance);
                return false;
            }

        }
        else if (state != ExecutingTempoPrefixesState)
        {
            return true;
        }
        else if (!TempoPrefixAwaiter.Remove(__instance.GetHashCode(), out awaiter))
        {
            throw new Exception("Awaiter not found");
        }

        (ITempoReturn result, object[] busValues) = awaiter.GetResult();
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder builder = ref AccessTools.StructFieldRefAccess<T, AsyncTaskMethodBuilder>(ref  __instance, "<>t__builder");
            builder.SetResult();
            return false;
        }
        WriteBackParamsToStateMachineStruct(ref __instance, busValues, originalMethod);
        state = -1;
        return true;
    }

    private static bool TempoPrefixWrapperVoidForClass<T>(ref T __instance) where T : IAsyncStateMachine
    {
        MethodInfo originalMethod = TargetMethodLookup[typeof(T)];
        ref int state = ref AccessTools.FieldRefAccess<T, int>(__instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[originalMethod];
            object[] values = PrepareValueBus(names, ref __instance, originalMethod);
            if (AccessTools.GetDeclaredFields(typeof(T)).Any(fi => fi.Name == "<>4__this"))
            {
                ref object instance = ref AccessTools.FieldRefAccess<T, object>(__instance, "<>4__this");
                awaiter = TempoPrefixWrapperAsync(instance, names, values, TempoReturn.Continue(), originalMethod).GetAwaiter();
            }
            else
            {
                awaiter = TempoPrefixWrapperAsync(null!, names, values, TempoReturn.Continue(), originalMethod).GetAwaiter();
            }

            if (!awaiter.IsCompleted)
            {
                TempoPrefixAwaiter[__instance.GetHashCode()] = awaiter;
                ref AsyncTaskMethodBuilder builder = ref AccessTools.FieldRefAccess<T, AsyncTaskMethodBuilder>(__instance, "<>t__builder");
                builder.AwaitOnCompleted(ref awaiter, ref __instance);
                return false;
            }

        }
        else if (state != ExecutingTempoPrefixesState)
        {
            return true;
        }
        else if (!TempoPrefixAwaiter.Remove(__instance.GetHashCode(), out awaiter))
        {
            throw new Exception("Awaiter not found");
        }

        (ITempoReturn result, object[] busValues) = awaiter.GetResult();
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder builder = ref AccessTools.FieldRefAccess<T, AsyncTaskMethodBuilder>(__instance, "<>t__builder");
            builder.SetResult();
            return false;
        }
        WriteBackParamsToStateMachineClass(ref __instance, busValues, originalMethod);
        state = -1;
        return true;
    }

    private static bool TempoPrefixWrapperValueForStruct<TState, TReturn>(ref TState __instance) where TState : struct, IAsyncStateMachine
    {
        MethodInfo originalMethod = TargetMethodLookup[typeof(TState)];
        ref int state = ref AccessTools.StructFieldRefAccess<TState, int>(ref __instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[originalMethod];
            object[] values = PrepareValueBus(names, ref __instance, originalMethod);
            if (AccessTools.GetDeclaredFields(typeof(TState)).Any(fi => fi.Name == "<>4__this"))
            {
                ref object instance = ref AccessTools.StructFieldRefAccess<TState, object>(ref __instance, "<>4__this");
                awaiter = TempoPrefixWrapperAsync(instance, names, values, TempoReturn<TReturn>.Continue(), originalMethod).GetAwaiter();
            }
            else
            {
                awaiter = TempoPrefixWrapperAsync(null!, names, values, TempoReturn<TReturn>.Continue(), originalMethod).GetAwaiter();
            }
            if (!awaiter.IsCompleted)
            {
                TempoPrefixAwaiter[__instance.GetHashCode()] = awaiter;
                ref AsyncTaskMethodBuilder<TReturn> builder = ref AccessTools.StructFieldRefAccess<TState, AsyncTaskMethodBuilder<TReturn>>(ref __instance, "<>t__builder");
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref __instance);
                return false;
            }
        }
        else if (state != ExecutingTempoPrefixesState)
        {
            return true;
        }
        else if (!TempoPrefixAwaiter.Remove(__instance.GetHashCode(), out awaiter))
        {
            throw new Exception("Awaiter not found");
        }

        (ITempoReturn iResult, object[] busValues) = awaiter.GetResult();
        TempoReturn<TReturn> result = TempoReturn<TReturn>.FromITempoReturn(iResult);
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder<TReturn> builder = ref AccessTools.StructFieldRefAccess<TState, AsyncTaskMethodBuilder<TReturn>>(ref __instance, "<>t__builder");
            builder.SetResult(result.Value!);
            return false;
        }
        WriteBackParamsToStateMachineStruct(ref __instance, busValues, originalMethod);
        state = -1;
        return true;
    }

    private static bool TempoPrefixWrapperValueForClass<TState, TReturn>(ref TState __instance) where TState : IAsyncStateMachine
    {
        MethodInfo originalMethod = TargetMethodLookup[typeof(TState)];
        ref int state = ref AccessTools.FieldRefAccess<TState, int>(__instance, "<>1__state");
        TaskAwaiter<(ITempoReturn, object[])> awaiter;
        if (state == -1)
        {
            state = ExecutingTempoPrefixesState;
            string[] names = ParameterBusSchedule[originalMethod];
            object[] values = PrepareValueBus(names, ref __instance, originalMethod);
            if (AccessTools.GetDeclaredFields(typeof(TState)).Any(fi => fi.Name == "<>4__this"))
            {
                ref object instance = ref AccessTools.FieldRefAccess<TState, object>(__instance, "<>4__this");
                awaiter = TempoPrefixWrapperAsync(instance, names, values, TempoReturn<TReturn>.Continue(), originalMethod).GetAwaiter();
            }
            else
            {
                awaiter = TempoPrefixWrapperAsync(null!, names, values, TempoReturn<TReturn>.Continue(), originalMethod).GetAwaiter();
            }
            if (!awaiter.IsCompleted)
            {
                TempoPrefixAwaiter[__instance.GetHashCode()] = awaiter;
                ref AsyncTaskMethodBuilder<TReturn> builder = ref AccessTools.FieldRefAccess<TState, AsyncTaskMethodBuilder<TReturn>>(__instance, "<>t__builder");
                builder.AwaitUnsafeOnCompleted(ref awaiter, ref __instance);
                return false;
            }
        }
        else if (state != ExecutingTempoPrefixesState)
        {
            return true;
        }
        else if(!TempoPrefixAwaiter.Remove(__instance.GetHashCode(), out awaiter))
        {
            throw new Exception("Awaiter not found");
        }

        (ITempoReturn iResult, object[] busValues) = awaiter.GetResult();
        TempoReturn<TReturn> result = TempoReturn<TReturn>.FromITempoReturn(iResult);
        if (!result.IsContinuation)
        {
            state = -2;
            ref AsyncTaskMethodBuilder<TReturn> builder = ref AccessTools.FieldRefAccess<TState, AsyncTaskMethodBuilder<TReturn>>(__instance, "<>t__builder");
            builder.SetResult(result.Value!);
            return false;
        }
        WriteBackParamsToStateMachineClass(ref __instance, busValues, originalMethod);
        state = -1;
        return true;
    }

    private static void WriteBackParamsToStateMachineStruct<TState>(ref TState asyncStateMachine, object[] busValues, MethodInfo originalMethod) where TState : struct, IAsyncStateMachine
    {
        string[] busNames = ParameterBusSchedule[originalMethod];
        foreach (FieldInfo field in typeof(TState).GetDeclaredFields())
        {
            int indexOnBus = busNames.IndexOf(field.Name);
            if (indexOnBus == -1)
            {
                continue;
            }

            if (field.FieldType.IsValueType)
            {
                typeof(TempoPatchInfo).DeclaredMethod(nameof(WriteValueByRefToStruct))
                    .MakeGenericMethod(typeof(TState), field.FieldType)
                    .CreateDelegate<ValueRefWriter<TState>>()(ref asyncStateMachine, field, busValues[indexOnBus]);
            }
            else
            {
                ref object refToField = ref AccessTools.StructFieldRefAccess<TState, object>(ref asyncStateMachine, field);
                refToField = busValues[indexOnBus];
            }
        }
    }

    private static void WriteValueByRefToStruct<TState, TField>(ref TState asyncStateMachine, FieldInfo field, object value)
        where TState : struct, IAsyncStateMachine where TField : struct
    {
        ref TField fieldRef = ref AccessTools.StructFieldRefAccess<TState, TField>(ref asyncStateMachine, field);
        fieldRef = (TField)value;
    }

    private static void WriteBackParamsToStateMachineClass<TState>(ref TState asyncStateMachine, object[] busValues, MethodInfo originalMethod) where TState : IAsyncStateMachine
    {
        string[] busNames = ParameterBusSchedule[originalMethod];
        foreach (FieldInfo field in typeof(TState).GetDeclaredFields())
        {
            int indexOnBus = busNames.IndexOf(field.Name);
            if (indexOnBus == -1)
            {
                continue;
            }

            if (field.FieldType.IsValueType)
            {
                typeof(TempoPatchInfo).DeclaredMethod(nameof(WriteValueByRefToClass))
                    .MakeGenericMethod(typeof(TState), field.FieldType)
                    .CreateDelegate<ValueRefWriter<TState>>()(ref asyncStateMachine, field, busValues[indexOnBus]);
            }
            else
            {
                ref object refToField = ref AccessTools.FieldRefAccess<TState, object>(asyncStateMachine, field);
                refToField = busValues[indexOnBus];
            }
        }
    }

    private static void WriteValueByRefToClass<TState, TField>(ref TState asyncStateMachine, FieldInfo field, object value)
        where TState : IAsyncStateMachine where TField : struct
    {
        ref TField fieldRef = ref AccessTools.FieldRefAccess<TState, TField>(asyncStateMachine, field);
        fieldRef = (TField)value;
    }
}