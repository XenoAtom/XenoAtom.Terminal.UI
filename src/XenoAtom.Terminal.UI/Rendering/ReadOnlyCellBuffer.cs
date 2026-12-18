// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Rendering;

/// <summary>Provides a borrowed, read-only view over a cell buffer.</summary>
/// <remarks>
/// The view shares the underlying storage and is valid until the buffer is modified.
/// A view obtained from an app verifies thread access and frame version on every read. Read it between render passes. Reacquire it after rendering or resizing, because previous views become invalid.
/// Reading a default-constructed view throws <see cref="InvalidOperationException"/>.
/// </remarks>
public readonly struct ReadOnlyCellBuffer
{
    private readonly CellBuffer? _buffer;
    private readonly TerminalApp? _owner;
    private readonly long _frameVersion;

    internal ReadOnlyCellBuffer(CellBuffer buffer, TerminalApp? owner = null, long frameVersion = 0)
    {
        _buffer = buffer;
        _owner = owner;
        _frameVersion = frameVersion;
    }

    private CellBuffer Buffer
    {
        get
        {
            if (_owner is { } owner && owner.FrameVersion != _frameVersion)
            {
                throw new InvalidOperationException("The cell buffer view is stale. Reacquire it from TerminalApp.Screen after rendering.");
            }
            return _buffer ?? throw new InvalidOperationException("The cell buffer view is not initialized.");
        }
    }

    /// <summary>Gets the buffer width in cells.</summary>
    /// <exception cref="InvalidOperationException">The view is uninitialized, stale, or owned by an app running on another thread.</exception>
    public int Width => Buffer.Width;

    /// <summary>Gets the buffer height in cells.</summary>
    /// <exception cref="InvalidOperationException">The view is uninitialized, stale, or owned by an app running on another thread.</exception>
    public int Height => Buffer.Height;

    /// <summary>Reads one glyph cell.</summary>
    /// <param name="x">The zero-based column.</param>
    /// <param name="y">The zero-based row.</param>
    /// <returns>The glyph, style and occupied width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside the buffer.</exception>
    /// <exception cref="InvalidOperationException">The view is uninitialized, stale, or owned by an app running on another thread.</exception>
    public TerminalGlyphCell GetCell(int x, int y) => Buffer.GetCell(x, y);

    /// <summary>Copies a row without allocating strings for individual Unicode scalars.</summary>
    /// <param name="y">The zero-based row.</param>
    /// <param name="destination">Storage for at least Width cells. Extra elements are untouched.</param>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the buffer.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    /// <exception cref="InvalidOperationException">The view is uninitialized, stale, or owned by an app running on another thread.</exception>
    public void CopyRow(int y, Span<TerminalGlyphCell> destination) => Buffer.CopyRow(y, destination);

    /// <summary>Gets the text of one row, preserving trailing spaces and omitting continuation cells.</summary>
    /// <param name="y">The zero-based row.</param>
    /// <returns>The row text.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the buffer.</exception>
    /// <exception cref="InvalidOperationException">The view is uninitialized, stale, or owned by an app running on another thread.</exception>
    public string GetLine(int y) => Buffer.GetLine(y);

    /// <summary>Gets the buffer text, with rows separated by newline characters.</summary>
    /// <returns>The buffer text.</returns>
    /// <exception cref="InvalidOperationException">The view is uninitialized, stale, or owned by an app running on another thread.</exception>
    public string GetText() => Buffer.GetText();
}
