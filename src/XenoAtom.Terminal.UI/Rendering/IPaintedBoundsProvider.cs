// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Geometry;

namespace XenoAtom.Terminal.UI.Rendering;

/// <summary>
/// Implemented by a visual that paints less than its arranged bounds, such as an overlay arranged over the whole screen
/// that paints a popup, to tell which cells it paints.
/// </summary>
/// <remarks>
/// A graphics presenter can use it to keep graphics clear of the popup. Find the providers in the visual tree for each
/// frame, on the UI thread after layout: the value describes the current layout, not what was painted before.
/// </remarks>
public interface IPaintedBoundsProvider
{
    /// <summary>
    /// Gets the cells painted by the visual, in the same coordinates as its <see cref="Visual.Bounds"/>, or an empty
    /// rectangle when it paints nothing (hidden or not attached to an app).
    /// </summary>
    Rectangle PaintedBounds { get; }
}
