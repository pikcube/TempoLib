# TempoLib

A simple library built on top of Harmony to allow you to run async code in a prefix or postfix when patching a Task returning method, built for use when modding Slay the Spire 2.

### Why Use Tempo

Harmony does not await async patch methods, and instead treats all patch methods as synchronous. This is a problem if you have async code that needs to run after an async method completes or before an async method starts.

There exists a workaround for postfixes, where you inject the `__result`, await it yourself, then return a new task that can get awaited at the call site, but prefixes had no such workarounds, which makes it very hard to execute async calls before an async method started execution without performing transpiler patches or messing with the state machine.

Tempo does await patch methods, allowing for modders to write async patch methods like they would any other patch method, while Tempo handles making sure all those calls get awaited and executed at the right time.

### Setting up Tempo

To use Tempo, you'll need to add Tempo as a dependency for your mod. You can do this by subscribing to `Pikcube.TempoLib` on NuGet, and adding a dependency reference to your mod's manifest.

```json
    {
      "id": "TempoLib",
      "min_version": "v1.0.0"
    }
```

You can find Tempo in the Steam Workshop at this link. https://steamcommunity.com/sharedfiles/filedetails/?id=3854502563. Shout out to Bird for the logo.

### How to use Tempo

Creating a tempo patch is very similar to creating a harmony patch, just using slightly different annotations.

```cs
[TempoPatch(typeof(MindRot), nameof(MindRot.OnChosen))]
public class MindRotPatch() : CustomSingletonModel(HookType.Combat)
{
    [TempoAsyncPrefix]
    public static void SignalOnChosenStart(MindRot __instance)
    {
        MindRotsInProgress.Add(__instance);
    }

    [TempoAsyncPostfix]
    public static void SignalOnChosenComplete(MindRot __instance)
    {
        MindRotsInProgress.Remove(__instance);
    }
}
```

To apply your patches, you can create an instance of Tempo and call `PatchAll`.

```cs
    public static void Initialize()
    {
        //Harmony initalization you probably already have
        Harmony harmony = new(ModId);
        harmony.PatchAll();

        //Tempo initializtion you need to add
        Tempo tempo = new(ModId);
        tempo.PatchAll();
    }
```

You can also use `PatchType` and `Patch` to apply patches more manually.

Tempo can only target methods that return either a `Task` or a `Task<T>`. Other return types are not supported at this time.

Tempo patches classes must be placed on a class, and patch methods must be static. You can either mark them with their corresponding annotation, or you can use the reserved names `Prefix`, `PrefixAsync`, `Postfix`, and `PostfixAsync`.

Patch methods must be static, arguments can be injected by either matching their name, using the name `__X` where X is the 0 based positional index, or by using `object[] __args[]` to get all arguments directly.

You may also inject `__instance` to get the current value of `this` for the executing function, and in postfixes only you can inject `__result` to get the _unwrapped_ return value (no `await __result` required).

Tempo also supports injecting `__originalMethod` and `__runOriginal`, which function the way they do in Harmony.

### Prefix Methods

Prefix methods must be static and return one of the following types

1. `void`
2. `ITempoReturn`
3. `Task`
4. `Task<ITempoReturn>`

Task returning methods may be async or return a task directly.

If you with to cancel execution of a method and set its return value directly, you must return either `ITempoReturn` (if your code is synchronous), or `Task<ITempoReturn>` if your code is not synchronous. 
* To cancel the original function, you need to return a value of `TempoReturn.Return();` (if the original method returns a `Task`), or `TempoReturn<T>.Return(VALUE);` (if the original method returns a `Task<T>`).
* If you want to let the original run, you can instead return, `TempoReturn.Continue();` or `TempoReturn<T>.Continue();`.

If your patch method is synchronous, you may use ref parameter to modify the function's arguments. However, C# async methods do not allow you to pass values by reference, so you will instead need to wrap your parameter as a `TempoRef<T>` and modify the value inside the wrapper. (You are welcome to also wrap your arguments inside a `TempoRef<T>` for synchronous prefixes, but it isn't required).

```cs
[TempoPatch(typeof(DummyAsyncMethods), nameof(DummyAsyncMethods.AssertTruth))]
public static class TruthPatch
{
    public static async Task PrefixAsync(TempoRef<bool> isTruth)
    {
        isTruth.Value = true;
        await Task.Yield();
    }
}
```

### Postfix Methods

Postfixes methods must be static and must return either
1. `void`
2. `Task`
3. `T`
4. `Task<T>`

Task returning methods may be async or return a task directly.

If you wish to modify the return value of an async method returning a `Task<T>`, you must return either T or a `Task<T>`. The unwrapped result (after being awaited) can be injected via `T __result` whether you are creating a sync or an `async` Postfix. Tempo will rewrap this value in a new Task after all Postfixes have executed.

### Transpilers

Tempo does not provide any additional support for transpilers outside of what Harmony already offers. This may change if there is demand for a specific feature.

# How It Works

Tempo uses reflection instead of dynamic IL generation to comply with Spire 2's modding rules. This means that there is some memory overhead and boxing that occurs when Tempo executes.

Tempo opts to use a single shared harmony patch whenever possible, opting to handle looping over Tempo patches internally. This was done to simplify state machine patches, as all prefixes can share the same starting state instead of needing a registry of used states to ensure two patches don't overlap.

Tempo reserves state -5, -6, -7, -8, and -9 for internal use. Any harmony state machine patches should avoid using these states to maintain compatibility with Tempo. 

### Async Prefixes

If the method you are targeting is a true async method that has a compiler generated state machine, tempo patches an additional state (currently `-7`) onto the state machine and remain in that state until the `PrefixWrapperTask` finishes execution. Tempo manually sets up a continuation by getting the awaiter and hooking up a continuation using `AwaitUnsafeOnCompleted` (since the context capture is handled by the state machine's `Start` method). After the prefixes have executed, we set the state back to -1 and enter MoveNext for normal execution.

If the method you are targeting does not generate a state machine, then Tempo will replace the return value with a new Task that calls the original method after all prefixes have run.

### Async Postfixes

Async postfixes just use a harmony patch that replaces the Task returned by the target method with a new task that

1. Awaits the original result.
2. Executes any postfixes (awaiting as necessary)
3. Returns a new task wrapping the return value.
