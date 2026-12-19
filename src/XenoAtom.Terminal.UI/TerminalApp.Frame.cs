// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Rendering;

namespace XenoAtom.Terminal.UI;

public sealed partial class TerminalApp
{
    /// <summary>
    /// Gets a borrowed read-only view of the cells of the last rendered frame.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read it on the UI thread between render passes, for example to draw the frame in another surface. The view does
    /// not copy the cells: it is valid until the next render pass and throws when read after it (or after a resize), so
    /// get this property again for each frame. Use <see cref="FrameIndex"/> to know whether a pass ran.
    /// </para>
    /// <para>
    /// The view holds the text and style of each cell: the cursor, the built-in debug overlay, hyperlinks and graphics
    /// are not part of it. In inline mode it covers the app's live region, which can be taller than the terminal.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Called outside the UI thread, before the first frame, or while a frame is being rendered.
    /// </exception>
    public ReadOnlyCellBuffer Screen => new(GetCompletedFrameBuffer(), this, _renderFrameIndex);

    /// <summary>
    /// Gets the index of the latest render pass: 0 before the first frame, then incremented by each pass.
    /// </summary>
    /// <remarks>
    /// Compare two values to know whether a render pass ran in between. A pass can leave the cells identical (for example
    /// when only the cursor moved), so a new index does not imply new content. It is the same counter as
    /// <see cref="TerminalGraphicsPresentContext.FrameIndex"/>, which holds its low 32 bits.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Called outside the UI thread.</exception>
    public long FrameIndex
    {
        get
        {
            VerifyAccess();
            return _renderFrameIndex;
        }
    }

    /// <summary>
    /// Returns the buffer of a view created by <see cref="Screen"/> when it still shows the last completed frame.
    /// </summary>
    internal CellBuffer GetScreenViewBuffer(CellBuffer? buffer, long frameIndex)
    {
        var current = GetCompletedFrameBuffer();
        if (frameIndex != _renderFrameIndex || !ReferenceEquals(buffer, current))
        {
            throw new InvalidOperationException("The cell buffer view is stale. Reacquire it from TerminalApp.Screen after rendering.");
        }

        return current;
    }

    private CellBuffer GetCompletedFrameBuffer()
    {
        VerifyAccess();
        if (_isRendering)
        {
            // The buffer is being painted (and may hold the debug overlay): it is not a frame yet.
            throw new InvalidOperationException("The screen cannot be read while a frame is being rendered. Read TerminalApp.Screen between render passes.");
        }

        return _renderBuffer ?? throw new InvalidOperationException("No frame has been rendered yet.");
    }
}
