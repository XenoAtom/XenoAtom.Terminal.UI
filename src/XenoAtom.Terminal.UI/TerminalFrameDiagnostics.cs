// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Geometry;

namespace XenoAtom.Terminal.UI;

/// <summary>Frame diagnostics and the built-in overlay's current painted bounds. Timings use Stopwatch ticks.</summary>
public readonly record struct TerminalFrameDiagnostics(
    double Fps, long Frame, long MeasureTicks, long ArrangeTicks, long RenderTicks, long HostTicks,
    int Cells, int Characters, int MeasureCacheHits, int ArrangeCacheHits, int ClipSkips,
    bool NativeOverlayVisible, Rectangle NativeOverlayBounds);
