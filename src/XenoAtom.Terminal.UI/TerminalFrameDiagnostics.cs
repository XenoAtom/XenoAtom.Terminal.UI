// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Geometry;

namespace XenoAtom.Terminal.UI;

/// <summary>Frame diagnostics and the built-in overlay's current painted bounds. Timings use Stopwatch ticks.</summary>
/// <param name="Fps">Frames per second.</param>
/// <param name="Frame">Render pass index.</param>
/// <param name="MeasureTicks">Measurement duration.</param>
/// <param name="ArrangeTicks">Arrangement duration.</param>
/// <param name="RenderTicks">Scene rendering duration.</param>
/// <param name="HostTicks">Host rendering duration.</param>
/// <param name="Cells">Cells touched by the diff.</param>
/// <param name="Characters">Output characters.</param>
/// <param name="MeasureCacheHits">Measurement cache hits.</param>
/// <param name="ArrangeCacheHits">Arrangement cache hits.</param>
/// <param name="ClipSkips">Render clip skips.</param>
/// <param name="NativeOverlayVisible">Whether the overlay is visible.</param>
/// <param name="NativeOverlayBounds">The painted overlay bounds.</param>
public readonly record struct TerminalFrameDiagnostics(
    double Fps, long Frame, long MeasureTicks, long ArrangeTicks, long RenderTicks, long HostTicks,
    int Cells, int Characters, int MeasureCacheHits, int ArrangeCacheHits, int ClipSkips,
    bool NativeOverlayVisible, Rectangle NativeOverlayBounds);
