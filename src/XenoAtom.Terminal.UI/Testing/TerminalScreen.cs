// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Testing;

/// <summary>
/// A read-only view of the last frame rendered by a <see cref="TerminalApp"/>, cell by cell, read from the app's cell buffer
/// rather than re-parsed from its ANSI output.
/// </summary>
/// <remarks>
/// <para>
/// The view reflects the latest frame: read it between render passes of the app, or after a <see cref="TerminalAppDriver.Tick()"/> or
/// <see cref="TerminalAppDriver.Render"/>. Coordinates are zero-based cells; <c>x</c> is the column and <c>y</c> the row.
/// Members must be called on the app's UI thread.
/// </para>
/// <para>
/// It exposes the text and style of each cell only: hyperlinks are not exposed, and the terminal cursor and the debug overlay
/// (composited into the terminal output, not into the frame) are not part of it. With
/// <see cref="Hosting.TerminalHostKind.Inline"/> it covers the app's live region only, not the flow output written above it or
/// the rest of the terminal.
/// </para>
/// </remarks>
public sealed class TerminalScreen
{
    private readonly TerminalApp _app;

    internal TerminalScreen(TerminalApp app)
    {
        _app = app;
    }

    /// <summary>
    /// Gets the width of the last frame, in cells.
    /// </summary>
    /// <exception cref="InvalidOperationException">No frame has been rendered yet.</exception>
    public int Width => _app.Screen.Width;

    /// <summary>
    /// Gets the height of the last frame, in cells.
    /// </summary>
    /// <exception cref="InvalidOperationException">No frame has been rendered yet.</exception>
    public int Height => _app.Screen.Height;

    /// <summary>
    /// Gets the cell at the given position in the last frame.
    /// </summary>
    /// <param name="x">The column, from 0.</param>
    /// <param name="y">The row, from 0.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is outside the frame.</exception>
    /// <exception cref="InvalidOperationException">No frame has been rendered yet.</exception>
    public TerminalCell this[int x, int y]
    {
        get
        {
            var cell = _app.Screen.GetCell(x, y);
            var text = cell.Grapheme ?? (cell.Rune.Value == ' ' ? " " : cell.Rune.ToString());
            return new TerminalCell(text, cell.Style, cell.Width == 0);
        }
    }

    /// <summary>
    /// Gets the text of one row of the last frame. Trailing spaces are kept.
    /// </summary>
    /// <param name="y">The row, from 0.</param>
    /// <remarks>
    /// The string's length is not the number of cells: a glyph two cells wide contributes its text once, and a grapheme (an
    /// emoji sequence, a flag, a character outside the Basic Multilingual Plane) can be several UTF-16 characters. Use the
    /// indexer for cell-exact positions.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="y"/> is outside the frame.</exception>
    /// <exception cref="InvalidOperationException">No frame has been rendered yet.</exception>
    public string GetLine(int y) => _app.Screen.GetLine(y);

    /// <summary>
    /// Gets the text of the last frame: the rows joined by <c>'\n'</c>, trailing spaces kept.
    /// </summary>
    /// <exception cref="InvalidOperationException">No frame has been rendered yet.</exception>
    public string GetText() => _app.Screen.GetText();

    /// <summary>
    /// Returns the text of the last frame (see <see cref="GetText"/>), or a placeholder when no frame was rendered yet or when
    /// called outside of the app's UI thread (for example by a debugger). Never throws.
    /// </summary>
    /// <returns>The text of the last frame, or a placeholder.</returns>
    public override string ToString()
    {
        if (!_app.CheckAccess())
        {
            return "<TerminalScreen: read it on the app's UI thread>";
        }

        return _app.LastRenderBuffer is null ? "<no frame rendered>" : GetText();
    }

    /// <summary>
    /// Gets the app's render pass index. It can advance when the rendered cells are identical.
    /// </summary>
    public long FrameVersion => _app.FrameVersion;

    /// <summary>
    /// Copies a row into caller-owned storage without creating strings for individual Unicode scalars.
    /// </summary>
    /// <param name="y">The zero-based row.</param>
    /// <param name="destination">Storage for at least Width cells. Extra elements are left untouched.</param>
    /// <exception cref="InvalidOperationException">Called outside the UI thread or before the first frame.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the frame.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    public void CopyRow(int y, Span<TerminalGlyphCell> destination) => _app.Screen.CopyRow(y, destination);
}
