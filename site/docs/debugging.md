---
title: "Debugging & Performance Tools"
---

# Debugging & Performance Tools

XenoAtom.Terminal.UI includes built-in diagnostics to help you understand when and why the UI updates, and how much work
each frame performs.

## Debug overlay (F12)

In fullscreen apps (`Terminal.Run(...)`) and inline/live hosts (`Terminal.Live(...)`), press `F12` to toggle the debug
overlay.

The gesture is configurable via `TerminalAppOptions.ToggleDebugOverlayGesture` (default: `F12`).

![Debug Overlay](../img/debugging.png){.terminal}

> [!TIP]
> Keep the overlay enabled while developing dynamic UIs. It makes “silent” performance bugs obvious (for example: a
> control constantly re-measuring due to an unstable binding).

## What the overlay shows

### Frame and FPS

- `Frame`: monotonically increasing render frame index.
- `FPS`: frames per second (computed from the time between frames).

If FPS is low, use the timing lines below to see which stage is expensive.

### Tick and Update

- `Tick`: total time spent in the app loop for the tick.
- `Update`: time spent in the user `onUpdate` callback (your code).

If `Update` is high, you’re likely doing too much work in your update loop (I/O, allocations, heavy computations).

### Top timings

These are top-level timings for the previous completed render frame. The overlay is drawn before the host writes the
current frame, so host/total timings are intentionally shown with the `Top(prev)` label.

- `Measure`: total time spent measuring the visual tree.
- `Arrange`: total time spent arranging the visual tree.
- `Render`: total time spent rendering the visual tree into the `CellBuffer`.
- `Overlay`: time spent composing the debug overlay on top of the scene buffer.
- `Host`: time spent diffing + writing output to the terminal.
- `Total`: total render frame time.

### Graphics presentation

When a graphics presenter is configured, the overlay adds graphics lines before the visual-call counters:

- `Gfx`: presenter name, whether it is buffered into the host frame, collected graphics command count, command collection
  time, buffered pending-output check time (`n/a` for non-buffered presenters), and the previous frame's graphics
  presentation time.
- `GfxImg: ... last`: image presenter protocol, latest presentation duration, number of encoded image frames, encode time,
  encoded payload bytes, and dropped real-time source frame versions for the latest presentation.
- `GfxImg: ... total`: cumulative image presentations, encoded frames, total and average encode time, effective
  encoded-frame rate (`encfps`), total payload bytes, and dropped frame versions.

Use these lines when a UI that appears visually static still has low FPS. For static images, `pending no` with non-zero
last/total image metrics usually means the expensive image work happened during an earlier presentation and current frames
are being driven by text/overlay diffing. For animated or real-time images, high `enc`/`payload` values point at graphics
encoding or terminal output volume rather than `CellBuffer` rendering.

### Layout passes

A layout measures and arranges the tree again when a value or a size changes after a visual has used it.

- `Layout`: the number of passes of this frame, or `no pass` when the frame ran no layout.
- `Layout: Last repeat`: the last layout that needed more than one pass, kept visible after the app returns to idle, and
  what made it repeat, for example `State<Int32>.Value, read by Measure of TextBlock`. The value was written after that read.
- `not settled`: the layout was stopped at the limit of 8 passes. Two visuals probably change each other's input.

One more pass costs little, because only the visuals that are out of date run again. A layout that does not settle is a bug: find
what writes the named value, and see [The read then write rule](binding.md#the-read-then-write-rule).

### Calls and caches

These lines show how many times each stage ran across all visuals in the frame:

- `Calls: DynamicUpdate`: how often visuals rebuilt internal children/models.
- `Calls: Prepare`: how often `PrepareChildren` ran.
- `Calls: Measure`: how many visuals were measured.
- `Calls: Arrange`: how many visuals were arranged.
- `Calls: Render`: how many visuals executed `RenderOverride`.

Cache counters indicate how many times the framework reused a previous result:

- `Cache` (Measure/Arrange): cache hits for layout.
- `ClipSkips`: render calls skipped because the visual was fully clipped.

If `Measure`/`Arrange` calls are high every frame, it often means:

- you are changing bindable state every frame (even when values don’t really change), or
- a control is reading state in a way that prevents caching (unstable dependencies).

### Scene repaint and dirty rectangles

- `Scene: Repaint`: the region of the real UI scene that the app chose to repaint for this frame.
- `Scene: Dirty`: the union of scene dirty rectangles reported during the frame.
- `Scene: Full yes/no`: whether the scene renderer used a full repaint.
- `Scene: Last ... ago`: the most recent scene repaint/dirty/full snapshot, kept visible after the app returns to idle.

When the overlay is the only thing updating, the scene lines stay at `<none>` / `no`. This is intentional: the overlay
is composed in a separate pass so it does not distort scene repaint diagnostics. The `Scene: Last ... ago` line is the
sticky context that lets you see what changed recently even after the current frame has already gone back to idle.

### Overlay composition

- `Overlay: (x,y) wxh`: the overlay rectangle on the composed frame.
- `overlay-only`: shown when the scene did not repaint and only the overlay was updated.

The overlay timing is reported separately so you can leave it on without confusing scene metrics.

### Host diff output

- `HostDiff: N chars`: how many output characters the host diff renderer wrote to the terminal.
- `HostDiff: N cells`: how many cells changed compared to the previous composed buffer.
- `full=yes/no`: whether the diff renderer forced a full redraw.

These numbers include overlay changes because they describe what the host actually wrote to the terminal.

If `HostDiff` is consistently high, you are rewriting many cells each frame (large animated regions, blinking cursors,
etc.).

### Focus and Hover

Shows the current focused and hovered visual type names. This is useful when debugging input routing and focus scopes.

## Using the overlay to optimize

### Symptom: constant Measure/Arrange every frame

Likely causes:

- some bindable property is changing each frame (even if it changes back), or
- the layout does not settle, because two visuals change each other's input.

Start by:

1. Read the `Layout` lines: they name the value that makes a layout repeat, and its reader.
2. Locate the region that animates/changes.
3. Check which stage is expensive (Measure/Arrange/Render).
4. Temporarily hide/disable parts of the tree to isolate the culprit.

### Symptom: high Render but low Diff

This usually means you are spending time rendering clipped or unchanged regions. Look at `ClipSkips`, and consider:

- reducing visual tree size,
- avoiding per-cell loops outside the clipped region,
- using virtualization (`DataGridControl`, `LogControl`) for large datasets.

## Frame diagnostics from code

The counters shown by the overlay are also available from code, with or without the overlay:

```csharp
app.IsFrameDiagnosticsEnabled = true;          // collect without showing the overlay

// later, on the UI thread
var diagnostics = app.GetFrameDiagnostics();   // the last completed frame
var layout = diagnostics.MeasureDuration + diagnostics.ArrangeDuration;
var output = diagnostics.DiffOutputChars;      // characters written to the terminal
var passes = diagnostics.LayoutPassCount;
var reason = app.GetLayoutRepeatReason();      // why the layout ran more than one pass, or null
```

- `IsFrameDiagnosticsEnabled` collects diagnostics while the overlay is hidden. Collection starts with the next render pass; setting the property does not request one.
- `IsDebugOverlayVisible` shows or hides the overlay, like the toggle gesture. Diagnostics are always collected while it is visible, and `DebugOverlayBounds` tells where it was painted (empty when it was not, for example when the rendered area is too small).
- `GetFrameDiagnostics()` returns the default value when nothing is collected or no frame was completed yet. Called while a frame is rendered, it returns the previous frame.

These members must be used on the app's UI thread.

## Reading the rendered frame

A host that draws the terminal cells itself (a preview in another surface, a recorder) reads the last frame from `app.Screen`, a borrowed `ReadOnlyCellBuffer`:

```csharp
TerminalGlyphCell[] row = [];
long lastFrame = 0;

void Capture(TerminalApp app)
{
    if (app.FrameIndex == lastFrame)
    {
        return;                                // no render pass since the last capture
    }

    lastFrame = app.FrameIndex;
    var screen = app.Screen;                   // valid until the next render pass
    if (row.Length < screen.Width)
    {
        row = new TerminalGlyphCell[screen.Width];
    }

    for (var y = 0; y < screen.Height; y++)
    {
        screen.CopyRow(y, row);                // no allocation
        for (var x = 0; x < screen.Width; x++)
        {
            var cell = row[x];
            // cell.Grapheme ?? cell.Rune, cell.Style, cell.Width (0 for the second cell of a wide glyph)
        }
    }
}
```

- Read `app.Screen` on the UI thread, between render passes. It throws while a frame is being rendered and before the first frame.
- The view does not copy the cells. It throws when read after the next render pass or after a resize: get `app.Screen` again for each frame.
- `app.FrameIndex` is 0 before the first frame and is incremented by each render pass. A pass can leave the cells identical, for example when only the cursor moved.
- The view holds the text and style of each cell. The cursor, the debug overlay, hyperlinks and graphics are not part of it; read the cursor from the focused visual's `ICursorProvider`. In inline mode it covers the app's live region.
- `CellBuffer.AsReadOnly()` gives the same read operations over a buffer you own, without these checks.

## Related

- [Rendering](rendering.md)
- [Binding](binding.md)
- [Layout](layout.md)
- [Testing](testing.md)
