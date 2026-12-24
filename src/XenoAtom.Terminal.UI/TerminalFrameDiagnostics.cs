// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Geometry;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Provides the counters and timings of the last completed frame of a <see cref="TerminalApp"/>.
/// </summary>
/// <remarks>
/// A snapshot is returned by <see cref="TerminalApp.GetFrameDiagnostics"/> while diagnostics are collected
/// (see <see cref="TerminalApp.IsFrameDiagnosticsEnabled"/> and <see cref="TerminalApp.IsDebugOverlayVisible"/>).
/// </remarks>
public readonly record struct TerminalFrameDiagnostics
{
    /// <summary>
    /// Gets the index of the render pass these diagnostics describe (see <see cref="TerminalApp.FrameIndex"/>).
    /// </summary>
    public long FrameIndex { get; init; }

    /// <summary>
    /// Gets the frame rate computed from the end of the two latest render passes.
    /// </summary>
    public double FramesPerSecond { get; init; }

    /// <summary>
    /// Gets the time spent measuring the visual tree.
    /// </summary>
    public TimeSpan MeasureDuration { get; init; }

    /// <summary>
    /// Gets the time spent arranging the visual tree.
    /// </summary>
    public TimeSpan ArrangeDuration { get; init; }

    /// <summary>
    /// Gets the time spent rendering the visual tree into the cell buffer.
    /// </summary>
    public TimeSpan RenderDuration { get; init; }

    /// <summary>
    /// Gets the time spent by the host diffing the cell buffer and writing to the terminal.
    /// </summary>
    public TimeSpan HostDuration { get; init; }

    /// <summary>
    /// Gets the approximate number of cells updated by the diff (sum of the changed ranges).
    /// </summary>
    public int DiffCellsTouched { get; init; }

    /// <summary>
    /// Gets the number of characters written to the terminal by the diff.
    /// </summary>
    public int DiffOutputChars { get; init; }

    /// <summary>
    /// Gets the number of measure calls answered from the layout cache.
    /// </summary>
    public int MeasureCacheHits { get; init; }

    /// <summary>
    /// Gets the number of arrange calls answered from the layout cache.
    /// </summary>
    public int ArrangeCacheHits { get; init; }

    /// <summary>
    /// Gets the number of visuals skipped while rendering because they were outside the clip.
    /// </summary>
    public int RenderClipSkips { get; init; }

    /// <summary>
    /// Gets the number of passes that the layout needed, or 0 when the frame ran no layout.
    /// </summary>
    /// <remarks>
    /// A layout runs another pass when a value or a size changes after a visual has used it.
    /// </remarks>
    public int LayoutPassCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether the layout reached the limit of passes with visuals that were still out of date.
    /// </summary>
    public bool IsLayoutUnsettled { get; init; }

    /// <summary>
    /// Gets a description, for a developer, of the last value that made the layout run another pass and of the visual that had
    /// already read it, or <see langword="null"/> when one pass was enough.
    /// </summary>
    public string? LayoutRepeatReason { get; init; }

    /// <summary>
    /// Gets a value indicating whether the built-in debug overlay was visible for this frame.
    /// </summary>
    public bool IsDebugOverlayVisible { get; init; }

    /// <summary>
    /// Gets the cells painted by the built-in debug overlay, or an empty rectangle when it was not painted.
    /// </summary>
    public Rectangle DebugOverlayBounds { get; init; }
}
