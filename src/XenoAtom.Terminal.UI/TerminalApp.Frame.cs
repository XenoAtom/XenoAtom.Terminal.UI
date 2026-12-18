// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Rendering;

namespace XenoAtom.Terminal.UI;

public sealed partial class TerminalApp
{
    /// <summary>Gets a borrowed read-only view of the current text buffer.</summary>
    /// <remarks>
    /// Read on the UI thread between render passes. Views from previous render passes throw on access, so reacquire after rendering or resizing.
    /// The view covers the live region in inline mode and excludes the cursor, composited debug overlay,
    /// hyperlinks and graphics commands.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Called off the UI thread or before the first frame.</exception>
    public ReadOnlyCellBuffer Screen => new(GetRequiredRenderBuffer(), this, _renderFrameIndex);

    /// <summary>Gets the render pass index, which may advance even when the cells are identical.</summary>
    /// <exception cref="InvalidOperationException">Called off the UI thread or before the first frame.</exception>
    public long FrameVersion
    {
        get
        {
            GetRequiredRenderBuffer();
            return _renderFrameIndex;
        }
    }
}
