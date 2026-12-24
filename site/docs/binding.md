---
title: "Binding & State"
---

# Binding & State

XenoAtom.Terminal.UI uses a binding model designed for terminal UIs:

- property access is tracked during dynamic updates, layout, and rendering
- when state changes, only the affected visuals are invalidated

The goal is to let you build “live” UIs without manual invalidation calls (`RequestRender`, `MarkMeasureDirty`, …).

## State

`State<T>` is a small observable container used to drive UI:

```csharp
var name = new State<string>("Alex");

var ui = new VStack(
    new TextBlock(() => $"Hello {name.Value}"),
    new TextBox().Text(name)
);
```

> [!NOTE]
> `State<T>` is itself a bindable model: it is just a class with a single `[Bindable]` property named `Value`.
> Use `State<T>` for small, UI-only state. Use a custom bindable model when you want to group multiple related
> values together.

Conceptually, `State<T>` is similar to:

```csharp
public sealed partial class MyState<T>
{
    [Bindable] public partial T Value { get; set; }
}
```

## Tracking contexts (what gets invalidated)

Bindable values are tracked when they are *read* during a “tracking context”, including:

- dynamic updates / composition (building children, reacting to changes)
- `PrepareChildren`
- layout (`Measure` / `Arrange`)
- `Render`

When a tracked value changes, the framework re-runs only the relevant passes for the affected visuals.

> [!IMPORTANT]
> For tracking to work, always read bindable state through the **property**, not a private backing field. The analyzer that comes
> with the package reports such a read in a phase of a visual, such as `MeasureCore`, as warning `XATUI010`.

A visual also depends on a control that it reads before the control is part of the running app, for example a status text over
an editor that a `ScrollViewer` or a tab page attaches later. It does not depend on what it is building: a `ComputedVisual`
factory that reads a control it has just created, or that places an existing control inside what it creates, does not run again
when that control changes, as long as the control stays there. Once the control is attached, reading it is a dependency as any
other.

## Selective dependency tracking (advanced)

Sometimes you want to read or write bindable state **without** recording it as a dependency of the current tracking context.
This is most common inside a `ComputedVisual` factory:

- A *tracked* state should rebuild the computed subtree.
- A *non-tracked* state is only used for side effects or snapshots and should **not** cause rebuilds.

This matters because `ComputedVisual` runs its factory during `PrepareChildren`, which is a tracking context. Any bindable
state you read while constructing the subtree is recorded as a dependency of that `ComputedVisual`. If you later *write*
to that same state as part of normal UI operations, it will trigger the `ComputedVisual` to rebuild, re-running the
factory and potentially reinitializing the subtree (often resulting in surprising “reset” behavior).

To read one value without a dependency, use `Peek()` on its `State<T>` or `Binding<T>`
(see [Reading without a dependency](#reading-without-a-dependency)). For a block of code, `BindingManager` has two scopes:

- `BindingManager.Current.SuppressReadTracking()` records no dependency for the bindable reads in the scope.
- `BindingManager.Current.SuppressWriteTracking()` does not tell the visuals about the writes in the scope. Values that are bound to
  what is written still follow it.

> [!IMPORTANT]
> A scope affects **all** bindable reads or writes within it, those of the controls you call included. Keep it small and always use
> `using` so that tracking is restored. Only the reads of a visual that is measured, arranged or updated within the scope are still
> recorded, for that visual.

`BindingManager.Current` is the binding manager of the calling thread: each thread has its own, so tracking scopes,
suppression scopes, `RunAfterTracking`, `ValueChanged` and `EnableDependencyLoopCheck` only apply to the thread they are used on
(the UI thread of the app running on it). Use these helpers on the UI thread, and do not await inside their `using` scopes.

### Example: a `ComputedVisual` with tracked and untracked state

In this example, `mode` is tracked (changes should rebuild), while `telemetry` is read and updated without becoming a dependency:

```csharp
var mode = new State<int>(0);
var telemetry = new State<int>(0);

var view = new ComputedVisual(() =>
{
    // Tracked dependency: changing mode rebuilds the subtree.
    var currentMode = mode.Value;

    // Untracked: reading/updating telemetry should not rebuild this ComputedVisual.
    var snapshot = telemetry.Peek();
    telemetry.Value = snapshot + 1;

    return new TextBlock($"Mode: {currentMode} (telemetry={snapshot})");
});
```

Notes:

- `SuppressReadTracking` is for calling code that reads many values, such as a method of a control.
- `SuppressWriteTracking` leaves on the screen what was computed from the old value. Do not use it to avoid an exception:
  see [The “read then write” rule](#the-read-then-write-rule).
- `RunAfterTracking` is useful when an operation must not happen during layout/render/input tracking itself
  (for example, dispatching a routed event or synchronizing derived state after clamping with local variables).

## Deferred work after tracking

Some operations should never run *inside* a tracking context, even if they are logically caused by work happening there.
Common examples are:

- raising routed events while layout/render/input dependency tracking is active
- mirroring a clamped/effective layout value back into a public bindable property
- firing change notifications that would otherwise run arbitrary user code during tracking

In those cases, keep the tracking-time computation local, then schedule the follow-up work with:

```csharp
BindingManager.Current.RunAfterTracking(() =>
{
    // Safe: runs after the outermost tracking context completes.
});
```

This keeps layout/render/input passes pure from follow-up side effects while still allowing state and notifications to
be synchronized immediately after tracking finishes.

## Bindable properties

Most public control properties are `[Bindable]` and participate in dependency tracking.
The source generator emits:

- property accessors wired into the binding hub
- fluent extension methods for `T`, `Func<T>`, and `Binding<T>` overloads

Generated bindable getters stay pure reads: they register the read and return the current backing field value. They do
not “catch up” by synchronizing from another source during a later `PrepareChildren` / `Measure` / `Arrange` / `Render`
read.

The three fluent forms map to two runtime mechanisms:

- `Property(value)` applies a direct value
- `Property(binding)` attaches an explicit push-driven `Binding<T>`
- `Property(() => expr)` on a `Visual` installs tracked computed configuration that re-runs during dynamic update

When a generated bindable property is attached to a `Binding<T>`, the framework synchronizes the local backing value as
soon as the source binding changes.

## Bindable models (your own data types)

You can also use `[Bindable]` on your own model classes so controls can bind to them directly.
This is especially useful for data-driven controls like [DataGridControl](controls/datagrid.md).

Example:

```csharp
using XenoAtom.Terminal.UI;

public enum WorkItemKind { Feature, Bug, Chore }
public enum WorkItemPriority { Low, Medium, High, Critical }

public sealed partial class WorkItem
{
    [Bindable] public partial bool Done { get; set; }
    [Bindable] public partial WorkItemKind Kind { get; set; }
    [Bindable] public partial WorkItemPriority Priority { get; set; }
    [Bindable] public partial int EstimateHours { get; set; }
    [Bindable] public partial string Title { get; set; } = string.Empty;
    [Bindable] public partial string Notes { get; set; } = string.Empty;
}
```

The generator produces a `Bind` helper (for bindings) and strongly-typed `BindingAccessor<T>` instances (for reuse):

### Binding a model to controls (forms)

```csharp
var model = new WorkItem();

var ui = new VStack(
    new HStack(new Switch().IsOn(model.Bind.Done), "Done").Spacing(1),
    new EnumSelect<WorkItemKind>().Value(model.Bind.Kind),
    new EnumSelect<WorkItemPriority>().Value(model.Bind.Priority),
    new NumberBox<int>().Value(model.Bind.EstimateHours),
    new TextBox().Text(model.Bind.Title),
    new TextArea().Text(model.Bind.Notes).MinHeight(5).MaxHeight(5).Scrollable()
);
```

### Reusing accessors (DataGrid, documents, schema)

```csharp
var done = WorkItem.Accessor.Done;
var title = WorkItem.Accessor.Title;
```

You can plug these accessors into the data grid document model without writing manual getters/setters:

```csharp
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.DataGrid;

var doc = new DataGridListDocument<WorkItem>()
    .AddColumn(WorkItem.Accessor.Done)
    .AddColumn(WorkItem.Accessor.Title);

doc.AddRow(new WorkItem { Done = false, Title = "Write docs" });
doc.AddRow(new WorkItem { Done = true, Title = "Ship v1" });

using var view = new DataGridDocumentView(doc);
var grid = new DataGridControl { View = view };
```

> [!NOTE]
> `[Bindable]` requires source generation. In most projects this is enabled automatically by referencing
> `XenoAtom.Terminal.UI` (which brings the generator as an analyzer). If you use custom build settings, ensure the
> source generator package is included so your partial properties are generated.

## When to use `Func<T>`

For bindable property fluent APIs on `Visual` receivers, `Func<T>` means "recompute this property during dynamic update
when the values read by the lambda change":

```csharp
new Button("Save")
    .IsVisible(() => filter.Value == "show");
```

The lambda reads the real upstream bindables directly. There is no intermediate synthetic binding source.

Semantics:

- `Property(value)` clears a prior computed function for that property.
- `Property(binding)` clears a prior computed function for that property.
- Direct setter assignment after computed configuration does not clear the recipe; the next dynamic update reapplies the computed value.

For non-visual bindable models, generated `Func<T>` overloads are one-shot: the function is evaluated immediately and
the resulting value is assigned once.

If you need a live custom binding source whose value changes over time, that source must notify changes explicitly.
Read-only does not imply pull-on-read behavior.

## Two-way binding

Some controls (TextBox/TextArea) can bind their value to a `State<string>` by providing a document wrapper that reads/writes the bound value.

## The “read then write” rule

A tracked run, such as one `Arrange` of a control, cannot **read** a bindable property and then **write** it: what the run has
computed from the old value would be wrong. The setter throws, and nothing is changed:

> Cannot read and then write `SomeControl.SomeProperty` within a same tracking context `Arrange of SomeControl`

The analyzer that comes with the package reports the obvious cases, such as `Count++` in `ArrangeCore`, as warning `XATUI011`.
Writing first and reading after is fine. What to do instead depends on why the run writes the value:

| The run writes the value to | Do this |
|---|---|
| use a safe value, such as a clamped index | compute it in a local variable and leave the property as it is |
| pass a result to a later phase, such as a width from `Measure` to `Arrange` | write an internal bindable property, and read it in the later phase only |
| publish a result or tell listeners | do it in `BindingManager.Current.RunAfterTracking(...)` |
| correct the value and go on with the corrected one | allow it for this property, as below |

The order of the phases does not limit where a value may be written. When `Arrange` writes a value that `Measure` has read, the layout
runs again before the frame is drawn (see [Layout passes](specs/binding_dirty_model_specs.md#layout-passes)).

### A property that a run corrects

A few values cannot be right before the layout is known, such as a scroll offset that has to stay within the size of a content.
Declare such a property with `AllowReadThenWrite`:

```csharp
[Bindable(AllowReadThenWrite = true)]
public partial int FirstRow { get; set; }

protected override void ArrangeCore(in Rectangle rect)
{
    FirstRow = Math.Clamp(FirstRow, 0, Math.Max(0, Rows.Count - rect.Height));

    // Read the property again: this run goes on with the corrected value.
    var firstRow = FirstRow;
    // …
}
```

A run that does not read the property again after the write is repeated, and so is any other run that has used the old value.

> [!IMPORTANT]
> The correction has to be stable: when the run is repeated with the corrected value, it must not change it again. A layout that
> does not settle is drawn as it is after a few passes.

The offsets of `ScrollModel` and `ScrollViewer` work this way. See [Scrolling](scrolling.md).

### Reading without a dependency

`Peek()` on a `State<T>` or a `Binding<T>` returns the current value without making the run depend on it. It is meant for commands that
compute the next value from the current one:

```csharp
// An update that calls this does not run again because of the offset it has just changed.
viewer.VerticalOffset = viewer.Bind.VerticalOffset.Peek() + 1;
```

A run that shows the value has to read the property, otherwise it is not updated when the value changes.

### A change that no property holds

A control can keep state that is not a bindable property, such as a cache or a list of matches. Give it a `LayoutTrigger`: call
`Track()` where the state is used, and `Raise()` where it changes. Everything that has tracked the trigger runs again.

```csharp
private readonly LayoutTrigger _matchesChanged;

public SearchableList()
{
    _matchesChanged = new LayoutTrigger(this, "Matches");
}

public int MatchCount
{
    get
    {
        _matchesChanged.Track();
        return _matches.Count;
    }
}

public void Search(string text)
{
    RebuildMatches(text);
    _matchesChanged.Raise();
}
```

The trigger is a part of its owner, as a bindable property is. Raise it only when the state is different: something that reads the
state and changes it each time it runs would never settle.

There is no need for a bindable version number that is incremented by hand. Incrementing one in a tracked run reads it and then writes
it, which throws.

## Custom controls (user code)

When building your own control:

1. Use `[Bindable]` for any state that affects layout or rendering.
2. Avoid mutating bindable properties during `Render`.
3. Let values flow from `PrepareChildren` to `Measure`, `Arrange` and `Render`. A value written in a later phase than the one that reads
   it costs another layout pass.

See also:

- [Text Editing](text-editing.md)
