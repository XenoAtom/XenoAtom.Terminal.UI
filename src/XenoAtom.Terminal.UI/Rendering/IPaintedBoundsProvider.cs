// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Geometry;

namespace XenoAtom.Terminal.UI.Rendering;

/// <summary>Provides the arranged region painted by an overlay with a larger layout footprint.</summary>
public interface IPaintedBoundsProvider
{
    /// <summary>Gets the paint region in the same coordinates as the visual's bounds.</summary>
    Rectangle PaintedBounds { get; }
}
