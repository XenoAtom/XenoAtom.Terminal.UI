// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Rendering;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// A wide glyph owns two cells: writing over one of them leaves no half behind.
/// </summary>
[TestClass]
public sealed class CellBufferWideGlyphTests
{
    private const string Wide = "界";
    private const string WideGrapheme = "👩‍💻";

    [TestMethod]
    [DataRow(Wide)]
    [DataRow(WideGrapheme)]
    public void NarrowGlyphOverTheFirstCell_BlanksTheSecondCell(string wide)
    {
        var buffer = new CellBuffer(4, 1);
        buffer.WriteText(0, 0, wide, default);
        Assert.AreEqual(2, buffer.GetCell(0, 0).Width);

        buffer.WriteText(0, 0, "A", default);

        AssertCell(buffer, 0, "A", 1);
        AssertCell(buffer, 1, " ", 1);
        Assert.AreEqual("A   ", buffer.GetLine(0));
    }

    [TestMethod]
    [DataRow(Wide)]
    [DataRow(WideGrapheme)]
    public void NarrowGlyphOverTheSecondCell_BlanksTheFirstCell(string wide)
    {
        var buffer = new CellBuffer(4, 1);
        buffer.WriteText(0, 0, wide, default);

        buffer.WriteText(1, 0, "A", default);

        AssertCell(buffer, 0, " ", 1);
        AssertCell(buffer, 1, "A", 1);
        Assert.AreEqual(" A  ", buffer.GetLine(0));
    }

    [TestMethod]
    [DataRow(Wide)]
    [DataRow(WideGrapheme)]
    public void WideGlyphOverTwoHalves_BlanksBothNeighbors(string wide)
    {
        var buffer = new CellBuffer(5, 1);
        buffer.WriteText(0, 0, wide + wide, default);

        // Over the second cell of the first glyph and the first cell of the second one.
        buffer.WriteText(1, 0, wide, default);

        AssertCell(buffer, 0, " ", 1);
        AssertCell(buffer, 1, wide, 2);
        Assert.AreEqual(0, buffer.GetCell(2, 0).Width);
        AssertCell(buffer, 3, " ", 1);
        Assert.AreEqual(" " + wide + "  ", buffer.GetLine(0));
    }

    [TestMethod]
    public void NarrowGlyphOverTheFirstCell_BlanksTheSecondCellOutsideTheClip()
    {
        var buffer = new CellBuffer(4, 1);
        buffer.WriteText(0, 0, Wide, default);

        // A terminal cannot keep half a glyph either: the clip limits what is written, not what the write breaks.
        buffer.PushClip(new Rectangle(0, 0, 1, 1));
        buffer.WriteText(0, 0, "A", default);
        buffer.PopClip();

        AssertCell(buffer, 0, "A", 1);
        AssertCell(buffer, 1, " ", 1);
    }

    [TestMethod]
    public void WideGlyphRewrittenWithItsSecondCellOutsideTheClip_StaysWhole()
    {
        var buffer = new CellBuffer(4, 1);
        buffer.WriteText(0, 0, Wide, default);

        buffer.PushClip(new Rectangle(0, 0, 1, 1));
        buffer.WriteText(0, 0, Wide, default);
        buffer.PopClip();

        AssertCell(buffer, 0, Wide, 2);
        Assert.AreEqual(0, buffer.GetCell(1, 0).Width);
    }

    [TestMethod]
    public void FullRepaint_WritesTheGlyphsAtTheirColumns()
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(4, 1)));
        using var renderer = new CellBufferDiffRenderer();
        var buffer = new CellBuffer(4, 1);
        buffer.Clear(Style.None);
        buffer.WriteText(0, 0, Wide + "B", Style.None);
        buffer.WriteText(0, 0, "A", Style.None);

        renderer.RenderFullscreen(terminal, buffer, wantsCursor: false, cursorX: 0, cursorY: 0);

        // B stays in the third column: the cell freed by the wide glyph is written as a blank.
        Assert.Contains("A B ", output.ToString());
    }

    [TestMethod]
    public void RegionSnapshot_RestoresAWideGlyphBrokenAtItsEdge()
    {
        var buffer = new CellBuffer(6, 1);
        buffer.WriteText(1, 0, Wide + Wide, default);
        var snapshot = new CellBufferRegionSnapshot();

        // The region starts on the second cell of one glyph and ends on the first cell of the other.
        snapshot.Save(buffer, new Rectangle(2, 0, 2, 1));
        buffer.WriteText(2, 0, "AB", default);
        AssertCell(buffer, 1, " ", 1);
        AssertCell(buffer, 4, " ", 1);

        snapshot.Restore(buffer);

        AssertCell(buffer, 1, Wide, 2);
        AssertCell(buffer, 3, Wide, 2);
        Assert.AreEqual(" " + Wide + Wide + " ", buffer.GetLine(0));
    }

    private static void AssertCell(CellBuffer buffer, int x, string text, int width)
    {
        var cell = buffer.GetCell(x, 0);
        Assert.AreEqual(text, cell.Grapheme ?? cell.Rune.ToString(), $"Text of cell {x}.");
        Assert.AreEqual(width, cell.Width, $"Width of cell {x}.");
    }
}
