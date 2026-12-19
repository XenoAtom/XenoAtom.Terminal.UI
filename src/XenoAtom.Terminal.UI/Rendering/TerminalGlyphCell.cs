// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;

namespace XenoAtom.Terminal.UI.Rendering;

/// <summary>
/// The glyph, style and width of one cell read from a <see cref="CellBuffer"/> (see <see cref="CellBuffer.GetCell"/> and
/// <see cref="CellBuffer.CopyRow"/>).
/// </summary>
/// <param name="Rune">
/// The Unicode scalar displayed in the cell when <paramref name="Grapheme"/> is <see langword="null"/>: a space for a
/// blank cell and for the second cell of a wide glyph.
/// </param>
/// <param name="Grapheme">
/// The text displayed in the cell when it is a grapheme of several code points (for example an emoji sequence), otherwise
/// <see langword="null"/>. The string is the one stored by the buffer: reading it does not allocate.
/// </param>
/// <param name="Style">The cell style (foreground, background and text decorations).</param>
/// <param name="Width">
/// The number of cells the glyph occupies in the buffer: 2 for a wide glyph, 1 otherwise (also for a wide glyph whose
/// second cell was clipped), and 0 for the second cell of a wide glyph, whose glyph is in the cell to the left.
/// </param>
public readonly record struct TerminalGlyphCell(Rune Rune, string? Grapheme, Style Style, int Width);
