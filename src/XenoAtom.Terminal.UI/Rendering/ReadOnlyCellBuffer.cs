// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Rendering;

/// <summary>Provides a borrowed, read-only view over a cell buffer.</summary>
/// <remarks>
/// <para>
/// The view shares the storage of the buffer: it does not copy the cells and shows the buffer as it is when read.
/// </para>
/// <para>
/// A view obtained from <see cref="TerminalApp.Screen"/> is checked on every read: it must be read on the UI thread,
/// between render passes, and before the next pass. Reacquire it after rendering or resizing, because previous views
/// throw. A view obtained from <see cref="CellBuffer.AsReadOnly"/> is not checked: the caller owns the buffer and must
/// not read the view while writing to it from another thread.
/// </para>
/// <para>
/// Reading a default-constructed view throws <see cref="InvalidOperationException"/>.
/// </para>
/// </remarks>
public readonly struct ReadOnlyCellBuffer
{
    private readonly CellBuffer? _buffer;
    private readonly TerminalApp? _owner;
    private readonly long _frameIndex;

    internal ReadOnlyCellBuffer(CellBuffer buffer, TerminalApp? owner = null, long frameIndex = 0)
    {
        _buffer = buffer;
        _owner = owner;
        _frameIndex = frameIndex;
    }

    private CellBuffer Buffer
    {
        get
        {
            if (_owner is { } owner)
            {
                return owner.GetScreenViewBuffer(_buffer, _frameIndex);
            }

            return _buffer ?? throw new InvalidOperationException("The cell buffer view is not initialized.");
        }
    }

    /// <summary>Gets the buffer width in cells.</summary>
    /// <exception cref="InvalidOperationException">The view is uninitialized, or it comes from an app and is stale, read while a frame is being rendered, or read outside the UI thread.</exception>
    public int Width => Buffer.Width;

    /// <summary>Gets the buffer height in cells.</summary>
    /// <exception cref="InvalidOperationException">The view is uninitialized, or it comes from an app and is stale, read while a frame is being rendered, or read outside the UI thread.</exception>
    public int Height => Buffer.Height;

    /// <summary>Reads one glyph cell.</summary>
    /// <param name="x">The zero-based column.</param>
    /// <param name="y">The zero-based row.</param>
    /// <returns>The glyph, style and occupied width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside the buffer.</exception>
    /// <exception cref="InvalidOperationException">The view is uninitialized, or it comes from an app and is stale, read while a frame is being rendered, or read outside the UI thread.</exception>
    public TerminalGlyphCell GetCell(int x, int y) => Buffer.GetCell(x, y);

    /// <summary>Copies a row without allocating strings for individual Unicode scalars.</summary>
    /// <param name="y">The zero-based row.</param>
    /// <param name="destination">Storage for at least Width cells. Extra elements are untouched.</param>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the buffer.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    /// <exception cref="InvalidOperationException">The view is uninitialized, or it comes from an app and is stale, read while a frame is being rendered, or read outside the UI thread.</exception>
    public void CopyRow(int y, Span<TerminalGlyphCell> destination) => Buffer.CopyRow(y, destination);

    /// <summary>Gets the text of one row, preserving trailing spaces and omitting continuation cells.</summary>
    /// <param name="y">The zero-based row.</param>
    /// <returns>The row text.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the buffer.</exception>
    /// <exception cref="InvalidOperationException">The view is uninitialized, or it comes from an app and is stale, read while a frame is being rendered, or read outside the UI thread.</exception>
    public string GetLine(int y) => Buffer.GetLine(y);

    /// <summary>Gets the buffer text, with rows separated by newline characters.</summary>
    /// <returns>The buffer text.</returns>
    /// <exception cref="InvalidOperationException">The view is uninitialized, or it comes from an app and is stale, read while a frame is being rendered, or read outside the UI thread.</exception>
    public string GetText() => Buffer.GetText();
}
