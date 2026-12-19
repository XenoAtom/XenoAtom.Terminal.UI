---
title: Designer Metadata
---

# Designer Metadata

An authoring tool (a visual designer, a property inspector, a code generator) needs to know, for each control, how to create it, which properties it can edit and where child visuals go. `XenoAtom.Terminal.UI.Design` provides this as descriptors generated at build time: no reflection, so it works in trimmed and Native AOT applications.

> [!WARNING]
> This API is experimental: its shape can still change between releases. Using it reports the diagnostic `XATUIEXP001`, which you acknowledge with `#pragma warning disable XATUIEXP001` or `<NoWarn>$(NoWarn);XATUIEXP001</NoWarn>`.

## The catalog

`DesignerControlCatalog` holds the descriptors of the built-in controls.

```csharp
using XenoAtom.Terminal.UI.Design;

// Every described control, for a palette.
foreach (var control in DesignerControlCatalog.Controls)
{
    Console.WriteLine(control.VisualType);
}

// One control, by its exact type.
DesignerControl? button = DesignerControlCatalog.Find(typeof(Button));
```

The catalog describes:

- `Visual` itself, for the properties every visual has.
- Every public control of the `XenoAtom.Terminal.UI.Controls` namespace that is not abstract.
- Generic controls closed over the type arguments the library registers: `NumberBox<int>`, `NumberBox<double>`, `Slider<int>`, `Slider<double>`, `Select<string>`, `ListBox<string>`, `OptionList<string>`, `RadioButtonList<string>`, `SelectionList<string>`, `DataPresenter<object>`, `EnumSelect<DayOfWeek>` and `EnumSelect<ConsoleColor>`.
- `EnumSelect<TEnum>` for the enum type of every editable property (`EnumSelect<TextAlignment>`, `EnumSelect<Align>` and so on), so that a tool can create an editor for each of them.

`Find` matches the exact type: a base type, a derived type or a generic control closed over other type arguments returns `null`. Describe those yourself (see [Describing your own controls](#describing-your-own-controls)).

Descriptors are created on first use and are immutable, and reading the catalog is thread-safe. Their accessors touch a visual and follow its thread affinity. Using the catalog keeps every described control in a trimmed application.

## A control descriptor

`DesignerControl` has:

- `VisualType`: the type described.
- `CanCreate` and `Create()`: creates a default instance. `CanCreate` is `false` for a type that is abstract or needs arguments.
- `Properties`: the editable properties, inherited ones included. `FindProperty(name)` finds one.
- `Slots`: the child slots, inherited ones included. `FindSlot(name)` finds one.
- `DefaultSlot`: the slot that receives a child by default: `Children` when the control has it, otherwise `Content`, or `null`.

## Editable properties

A property is editable when it is public, has a public setter and one of these types, or their nullable form: an enum, `bool`, `char`, `int`, `long`, `float`, `double`, `decimal`, `string`, `object`, `TimeSpan`, `Color`, `Thickness`, `ValidationMessage`. Other properties (brushes, templates, delegates, item lists) are set through the control's own API.

The value of a control (its text, selection or checked state) is editable. Interaction state that the control changes itself while it is used, such as the caret position, the pressed state of a button or a scroll offset, is left out.

`DesignerProperty` gives the `Name`, the `PropertyType`, the `DeclaringType` and whether the property `AcceptsNull`. One descriptor is shared by every control that inherits the property, so `IsEnabled` is the same instance for all of them.

```csharp
var textBlock = new TextBlock("before");
var descriptor = DesignerControlCatalog.Find(typeof(TextBlock))!;

// Untyped access, for a generic inspector.
DesignerProperty text = descriptor.FindProperty(nameof(TextBlock.Text))!;
text.SetValue(textBlock, "after");
object? current = text.GetValue(textBlock);

// Typed access reads and writes a value type without boxing.
var enabled = (DesignerProperty<bool>)descriptor.FindProperty(nameof(Visual.IsEnabled))!;
enabled.SetTypedValue(textBlock, false);
bool isEnabled = enabled.GetTypedValue(textBlock);
```

`SetValue` throws `ArgumentNullException` for `null` when `AcceptsNull` is `false`, and `ArgumentException` for a value of another type. An accessor used with a visual that is not of `DeclaringType` throws `InvalidCastException`. The control can also refuse a value, as its property setter does.

## Child slots

A `DesignerChildSlot` is a place of a control that holds child visuals. Its `Kind` says which members apply:

| Kind | Example | Members |
|---|---|---|
| `Single` | `Border.Content`, `DockLayout.Bottom`, `HSplitter.First` | `GetChild`, `SetChild` (with `null` to clear when `AcceptsNull`) |
| `Collection` | `VStack.Children`, `Table.HeaderCells` | `GetChildren` returns the live list: add, insert, remove or replace items |

```csharp
var stack = new VStack();
var slot = DesignerControlCatalog.Find(typeof(VStack))!.DefaultSlot!;
slot.GetChildren(stack).Add(new TextBlock("Hello"));

var dock = new DockLayout();
var bottom = DesignerControlCatalog.Find(typeof(DockLayout))!.FindSlot(nameof(DockLayout.Bottom))!;
bottom.SetChild(dock, new TextBlock("Status"));
bottom.SetChild(dock, null);
```

A single slot is a bindable property of type `Visual`. A plain `Visual` property refers to a visual that lives elsewhere (the `Anchor` of a `Popup`) and is not a slot. `Select<T>` and `EnumSelect<TEnum>` have no slot: they present the selected item in the content they inherit.

A visual has one parent. Placing a child that already has a parent, or the control itself or one of its ancestors, throws `InvalidOperationException` and leaves the current child in place: remove the child from its current slot first.

Composition that is not a visual in a property, such as grid cells, tab pages, tree nodes, menu items or data grid columns, uses the API of the control.

## Describing your own controls

The catalog covers the built-in controls only. For a control of your own, or a generic control closed over a type the library does not register, create the descriptor and keep it in a lookup of your application, next to the catalog:

```csharp
public sealed class Counter : ContentVisual
{
    public int Count { get; set; }
}

sealed class CountProperty() : DesignerProperty<int>(nameof(Counter.Count), typeof(Counter), acceptsNull: false)
{
    public override int GetTypedValue(Visual visual) => ((Counter)visual).Count;

    public override void SetTypedValue(Visual visual, int value) => ((Counter)visual).Count = value;
}

var content = new DesignerChildSlot(
    nameof(Counter.Content),
    typeof(Counter),
    static visual => ((Counter)visual).Content,
    static (visual, child) => ((Counter)visual).Content = child,
    acceptsNull: true);

var counter = new DesignerControl(typeof(Counter), static () => new Counter(), [new CountProperty()], [content], content);
```
