// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Scrolling;

/// <summary>
/// A scrollable visual whose height depends on the width of its viewport, because it wraps what it shows.
/// </summary>
internal interface IReflowingScrollable : IScrollable
{
    /// <summary>
    /// Gets the height of the content for a width of the viewport, without any change of the scroll model.
    /// </summary>
    /// <remarks>
    /// A scroll viewer shows its vertical bar when the content does not fit without it. The bar itself takes a column: content that
    /// only fits without it must not get one.
    /// </remarks>
    int GetExtentHeight(int viewportWidth);
}
