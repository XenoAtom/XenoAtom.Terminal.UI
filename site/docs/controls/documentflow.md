---
title: DocumentFlow
---

# DocumentFlow

`DocumentFlow` is a virtualized, scrollable feed of document items.
Each item is composed from blocks (paragraphs, tables, code blocks, or any visual-backed block).

![DocumentFlow](../../img/controls/documentflow.png){.terminal}

## Basic usage

```csharp
var flow = new DocumentFlow();

flow.Items.Add(new DocumentFlowItem
{
    Content = new FlowDocument()
        .AddParagraph("Hello from DocumentFlow"),
    Alignment = DocumentFlowAlignment.Left,
    MaxWidthPercent = 60,
});
```

`MaxWidthPercent` is evaluated from the available viewport width.
If both `MaxWidth` and `MaxWidthPercent` are provided, the most restrictive width is used.

## Conversation-style alignment

```csharp
flow.Items.Add(new DocumentFlowItem
{
    Content = new FlowDocument().AddParagraph("Left bubble"),
    Alignment = DocumentFlowAlignment.Left,
    MaxWidthPercent = 65,
});

flow.Items.Add(new DocumentFlowItem
{
    Content = new FlowDocument().AddParagraph("Right bubble"),
    Alignment = DocumentFlowAlignment.Right,
    MaxWidthPercent = 65,
});
```

## Mixed block content

```csharp
var table = new Table()
    .Headers("Key", "Value")
    .AddRow("Mode", "Fast");

var log = new LogControl().MaxHeight(4);
log.AppendLine("code: Console.WriteLine(\"Hello\")");

var document = new FlowDocument()
    .AddParagraph("Mixed content item")
    .Add(table)
    .Add(log);
```

## Changing content

A flow only measures what has changed, also when it holds many items. It notices these changes by itself, wherever the block is,
in the view or out of it:

- items that are added, replaced, moved or removed,
- blocks that are added to a `FlowDocument`,
- anything that changes the height of a hosted visual: its properties, its children, its styles, or a `State<T>` that it reads.

```csharp
var status = new State<string>("Running...");
flow.Items.Add(new DocumentFlowItem
{
    Content = new FlowDocument().Add(new TextBlock(() => status.Value) { Wrap = true }),
});

// Later, also when the item has scrolled out of the view:
status.Value = "Done. " + report;
```

The view keeps showing the same rows when something above it changes, unless it is at the start or follows the tail.

A block or a content of your own announces its changes with `Version`. Let a `State<int>` hold the number: a plain number is only
noticed the next time the flow is laid out.

```csharp
public sealed class MessageBlock : DocumentFlowBlock
{
    private readonly State<int> _version = new(0);
    private string _text = "";

    public string Text
    {
        get => _text;
        set
        {
            _text = value;
            _version.Value++;
        }
    }

    public override int Version => _version.Value;

    public override Visual CreateVisual() => new TextBlock(_text) { Wrap = true };

    public override bool TryUpdate(Visual visual)
    {
        ((TextBlock)visual).Text = _text;
        return true;
    }
}
```

Change documents, and the visuals they host, on the UI thread once a flow shows them.

## Follow-tail

`DocumentFlow` follows the tail by default for append-heavy feeds. When pinned, it also stays at the tail if visible tail content grows, such as a streamed `MarkdownControl` hosted inside a flow item.

```csharp
flow.FollowTail = false;   // disable auto-follow, even if the viewport is already at the tail
flow.FollowTail = true;    // re-enable auto-follow for subsequent appends
flow.ScrollToTail();       // enable follow-tail and jump to the end
flow.ScrollToTail(false);  // disable follow-tail (keeps current viewport)
```

When `FollowTail` is `false`, appending new items keeps the current viewport stable instead of advancing to the new tail.
Use `ScrollToTail()` when you want to immediately jump to the current tail and keep following afterwards.

## Scrolling

Arrow keys scroll one row by default. Configure keyboard and mouse-wheel increments independently when a feed should move
more quickly:

```csharp
flow.VerticalScrollStep = 2;
flow.WheelScrollStep = 3;
```

Set `WheelScrollStep` to `0` (the default) to use `VerticalScrollStep` for mouse-wheel input too. Each non-zero wheel
event moves by exactly this many rows; the raw wheel delta determines direction only because terminal backends report
different magnitudes for a single wheel action.

## Scroll to a specific item

Use item indexes to jump to a specific `DocumentFlowItem`.

```csharp
flow.ScrollToItem(42);       // throws if the index is invalid

if (!flow.TryScrollToItem(99))
{
    // index not found
}
```

`ScrollToItem` disables follow-tail mode, so subsequent appends do not force scrolling.

Use `MaxCapacity` to keep memory bounded for long-running sessions.

## Related

- [MarkdownControl](markdowncontrol.md)
- [Paragraph](paragraph.md)
- [Table](table.md)
- [LogControl](logcontrol.md)
- [DocumentFlow Specs](../specs/controls/documentflow.md)
