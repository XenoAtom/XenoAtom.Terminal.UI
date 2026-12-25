---
title: "Async & Await"
---

# Async & Await

XenoAtom.Terminal.UI supports `async` / `await`, but only in specific places and with a specific threading model.

The short version:

- `Terminal.LiveAsync(...)` and `Terminal.RunAsync(...)` support an asynchronous `onUpdate` callback.
- The UI is still single-threaded. Terminal.UI does not create a dedicated UI thread: the thread running the app is its UI thread.
- Terminal.UI installs a dispatcher-backed `SynchronizationContext` while the app is running.
- If an awaited operation resumes on the captured context, the continuation runs back on the UI thread.
- Routed event handlers such as `Click(...)` are synchronous. Treat `async void` handlers as unsupported.

If you keep that model in mind, the rest of the behavior is predictable.

## Mental model

Think of Terminal.UI as a single-threaded UI loop with an optional asynchronous update coroutine.

- `Terminal.Run(...)` / `Terminal.Live(...)` run the host loop on the calling thread.
- `Terminal.RunAsync(...)` / `Terminal.LiveAsync(...)` do not move the loop to another thread.
- The async part is the `onUpdate` callback, not the existence of a background UI loop.

While a hosted app is running, Terminal.UI binds `SynchronizationContext.Current` to its dispatcher. That means a normal:

```csharp
await SomeOperationAsync();
```

inside the async update callback captures the UI context by default and resumes there later.

## What happens after `await`

When the async update callback reaches an incomplete `await`:

1. The callback returns an incomplete task to the host loop.
2. Terminal.UI keeps processing input, animations, binding writes, and rendering while that task is pending.
3. When the awaited operation completes, the continuation is posted back to the dispatcher-backed synchronization context.
4. The continuation runs on the UI thread during a later loop iteration.

That "later loop iteration" detail matters:

- if the awaited task already completed, the callback may continue synchronously in the same tick;
- if it did not complete, resumption is effectively deferred to a later UI tick.

There is only one hosted async update callback in flight at a time. Terminal.UI will not invoke `onUpdate` again until the current async update task has completed.

## What stays responsive while awaiting

Awaiting in `onUpdate` does not freeze the app. While the callback task is pending, Terminal.UI still:

- processes terminal input;
- dispatches routed events;
- advances animations;
- applies bindable writes;
- renders when something invalidates the UI.

What pauses is only the next `onUpdate` invocation. That callback behaves like a cooperative coroutine, not like a re-entrant timer.

## UI thread rules

The UI thread of an app is the thread that runs it (`Run`, `RunAsync`, `Live`, `LiveAsync`). Each thread has its own current
`Dispatcher` (`Dispatcher.Current`) and `BindingManager` (`BindingManager.Current`): an app attaches the dispatcher
when it starts running and retires it when it stops, restoring the previous `SynchronizationContext`.
Only one app can run on a thread at a time, but several apps can run concurrently on different threads.

Most UI-facing types in Terminal.UI are dispatcher-bound (`DispatcherObject`):

- `Visual`
- `State<T>`
- `TerminalApp`
- other `DispatcherObject`-derived types

Thread affinity follows ownership, not the thread that created the object:

- a `Visual` belongs to the app it is attached to. It becomes free again when it is detached, unless another visual of the app
  depends on it or on a part of it, such as a node of a tree: it then belongs to the app as long as this is the case, so that no
  other thread changes it unnoticed;
- a `TerminalApp` belongs to the thread running it;
- a `State<T>` (or your own `DispatcherObject`) belongs to the first running app that reads it while tracking dependencies
  (for example when a bound visual renders it), until that app stops;
- a `Visual` that is not attached, or an item such as a `ProgressTask`, belongs to an app as long as a visual of the app depends
  on it: only the app's thread may then change it, or attach it to another app.

State ownership is scoped to that app run: starting another app on the same thread does not retain the old app's ownership.
A later app acquires the state only if it reads it while tracking dependencies.

An object without a running owner can be used from any thread. This is why you can build a tree on one thread and run it on
another. Once owned, reading or writing it from another thread throws an `InvalidOperationException`.

> [!NOTE]
> Bindable properties on plain objects (types that do not derive from `DispatcherObject`) carry no thread affinity and are not checked.
> Derive your view models from `DispatcherObject`, or use `State<T>`, to get thread checks.
> The lists of a part of a control, such as `TreeNode.Children` or `MenuItem.Items`, are checked: while an app shows the control,
> only the app's thread can change them.

Use the app's dispatcher when background work needs to publish results to the UI:

```csharp
await app.Dispatcher.InvokeAsync(() =>
{
    result.Value = fetchedText;
    isLoading.Value = false;
});
```

`app.Dispatcher` (or the `Dispatcher` of any visual attached to the app, or `context.App.Dispatcher` in an update callback)
reaches that app from any thread. `Dispatcher.Current` does not: on a background thread it returns the dispatcher of that
background thread, which is not attached to any app, so `Post`/`InvokeAsync` on it throw an `InvalidOperationException`.

Use:

- `Dispatcher.Post(...)` for fire-and-forget work queued to the UI thread;
- `Dispatcher.InvokeAsync(...)` when background code must await completion of a UI-thread update
  (when called on the UI thread itself, the delegate runs synchronously).

### Startup and shutdown

An app that is not running has an unbound `app.Dispatcher`; `Post` and `InvokeAsync` on it throw instead of targeting another
app on the caller's thread. Use `app.Post(...)` to queue startup work before `Run`.
A dispatcher captured during a completed run stays detached: it rejects `Post` and `InvokeAsync` even when the same app or
another app starts on that thread. Obtain the new run's dispatcher when starting new background work.

The captured synchronization context belongs to one run. Once that run ends, late and still-queued `await` continuations
resume on the thread pool, not inside a subsequent app. Cancel or await background work before stopping, and marshal explicitly
before accessing state owned by another running app. From outside the app's running UI thread, awaiting `DisposeAsync()`
waits for a blocking `Run()` to finish cleanup. On the app's own running UI thread, `DisposeAsync()` throws
`InvalidOperationException` to prevent a self-wait: call `Stop()` and dispose after the run returns.

The app's ambient terminal scope is removed independently of user-created inner scopes. An inner scope remains active until
its owner disposes it; afterwards it restores the terminal preceding the app, never the app's disposed terminal.
Cleanup attempts every resource release; if both the run and cleanup fail, `Run()` reports both errors in an `AggregateException`.

### Compatibility notes for 3.11

- `Dispatcher.Current` and binding-manager settings/events are per thread, not process-wide.
- Dispatchers are retired after each run; a captured dispatcher never targets a later run.
- `Dispatcher.CheckAccess()` tests its owning thread even when no app runs. Unbound `InvokeAsync` throws rather than invoking inline.
- `ToastService` searches the calling thread's app. From a worker without a host it returns `null`; marshal toast creation through `app.Dispatcher`.
- Plain bindable owners have no thread-affinity checks; use `DispatcherObject` or `State<T>` for checked ownership.

## `ConfigureAwait(false)` guidance

Inside the async update callback, default `await` behavior is usually what you want:

```csharp
await SomeOperationAsync();
status.Value = "Done"; // back on the UI thread
```

If you write this instead:

```csharp
await SomeOperationAsync().ConfigureAwait(false);
status.Value = "Done";
```

the continuation may run on a thread-pool thread. At that point, touching `status.Value`, a `Visual`, or other UI state is no longer safe.

Guidance:

- Do not use `ConfigureAwait(false)` in `onUpdate` if the continuation needs to touch UI state.
- Use `ConfigureAwait(false)` only for purely background continuation work.
- If you do use it, marshal back before changing UI state:

```csharp
var text = await client.GetStringAsync(uri).ConfigureAwait(false);
await context.App.Dispatcher.InvokeAsync(() => status.Value = text);
```

The same rule applies to any background `Task.Run(...)`, timer callback, or library callback: marshal back before mutating UI state.

## Recommended patterns

### Pattern 1: await directly in `onUpdate`

Use this when the hosted app itself is naturally driven by an async workflow:

```csharp
var progress = new State<double>(0);

await Terminal.LiveAsync(
    new ProgressBar().Value(progress),
    async _ =>
    {
        await Task.Delay(50);

        progress.Value = Math.Min(1.0, progress.Value + 0.05);
        return progress.Value >= 1.0
            ? TerminalLoopResult.StopAndKeepVisual
            : TerminalLoopResult.Continue;
    });
```

This is the simplest pattern, and it keeps the continuation on the UI thread as long as you do not opt out with `ConfigureAwait(false)`.

### Pattern 2: trigger async work from a synchronous event

Routed events such as `Click(...)` are synchronous, so trigger intent there and perform the `await` in `onUpdate`.

```csharp
var shouldLoad = new State<bool>(false);
var isLoading = new State<bool>(false);
var text = new State<string>("Idle");

var button = new Button("Load").Click(() =>
{
    if (!isLoading.Value)
    {
        shouldLoad.Value = true;
    }
});

await Terminal.RunAsync(
    new VStack(button, new TextBlock().Text(() => text.Value)),
    async _ =>
    {
        if (!shouldLoad.Value)
        {
            return TerminalLoopResult.Continue;
        }

        shouldLoad.Value = false;
        isLoading.Value = true;
        text.Value = "Loading...";

        var loaded = await LoadTextAsync();

        text.Value = loaded;
        isLoading.Value = false;
        return TerminalLoopResult.Continue;
    });
```

This keeps event handling synchronous while still allowing the real async work to live in the supported async host callback.

### Pattern 3: run background work and publish results through the dispatcher

Use this when the operation should run independently of the hosted update coroutine:

```csharp
var isLoading = new State<bool>(false);
var text = new State<string>("Idle");
var button = new Button("Load");

button.Click(() =>
{
    if (isLoading.Value)
    {
        return;
    }

    isLoading.Value = true;
    text.Value = "Loading...";

    // The button is attached to the running app: its dispatcher reaches the UI thread from any thread.
    var dispatcher = button.Dispatcher;
    _ = Task.Run(async () =>
    {
        try
        {
            var loaded = await LoadTextAsync().ConfigureAwait(false);
            await dispatcher.InvokeAsync(() =>
            {
                text.Value = loaded;
                isLoading.Value = false;
            });
        }
        catch (Exception ex)
        {
            await dispatcher.InvokeAsync(() =>
            {
                text.Value = ex.Message;
                isLoading.Value = false;
            });
        }
    });
});
```

This pattern is appropriate when a click starts background work that should not occupy the hosted async update callback.

> [!WARNING]
> Do not call `Dispatcher.Current` from inside `Task.Run(...)`: it returns the dispatcher of the thread-pool thread, not the app's one.

## Limitations

The current async support has explicit limits:

- Only the hosting update callback is async-aware.
- Routed event callbacks are synchronous.
- There is only one in-flight async `onUpdate` callback per hosted app.
- UI state still has thread affinity.

Practical implications:

- avoid `async void` event handlers;
- avoid blocking calls such as `.Result`, `.Wait()`, or long synchronous I/O on the UI thread;
- if you need concurrent background work, keep it off the UI thread and marshal results back.

## Event callback guidance

This is supported:

```csharp
button.Click(() => counter.Value++);
```

This is technically possible in C#, but not a supported Terminal.UI pattern:

```csharp
button.Click(async () =>
{
    await Task.Delay(100);
    counter.Value++;
});
```

Why it is discouraged:

- `Click(...)` is a synchronous routed event API;
- the routing system does not await handler completion;
- exceptions from `async void` do not integrate cleanly with the host loop;
- thread-affinity mistakes become easy to make.

Prefer one of the patterns above instead.

## Exceptions and cancellation

If the async update callback throws, the hosted run fails when Terminal.UI observes that task completion.

If the host cancellation token is canceled, the app stops on the UI thread just like the synchronous hosting APIs.

Keep cancellation explicit in long-running async work and propagate it to the operations you start.

## Best practices

- Use `LiveAsync` / `RunAsync` when the host update itself needs to await.
- Keep normal `await` behavior inside `onUpdate` unless you intentionally want to leave the UI context.
- Treat `State<T>` and visuals as UI-thread-bound objects.
- Use `app.Dispatcher.InvokeAsync(...)` or `app.Dispatcher.Post(...)` (or the dispatcher of an attached visual) to publish background results back to the UI.
- Use synchronous event handlers to express intent, then perform awaited work in `onUpdate` or in background tasks that marshal back to the dispatcher.
- Do not assume `onUpdate` is re-entrant; one async update callback runs at a time.

## See also

- [Hosting](hosting.md)
- [Binding](binding.md)
- [Input](input.md)
