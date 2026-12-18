// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;

namespace XenoAtom.Terminal.UI;

/// <summary>A rendered glyph cell. Width counts occupied cells after clipping.</summary>
/// <param name="Rune">The Unicode scalar when no grapheme is stored.</param>
/// <param name="Grapheme">The stored text element, if present.</param>
/// <param name="Style">The cell style.</param>
/// <param name="Width">The occupied cell count, or zero for a continuation.</param>
public readonly record struct TerminalGlyphCell(Rune Rune, string? Grapheme, Style Style, int Width);
