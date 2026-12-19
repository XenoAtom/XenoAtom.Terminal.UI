// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Ansi;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Testing;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class GraphicsRepaintTests
{
    private const string ClearScreen = "\x1b[2J";

    [TestMethod]
    [DataRow("QRST", 0, "\x1b[1;1HQ", "RST")]
    [DataRow("QRST", 2, "\x1b[1;3HS", "QRT")]
    // Damage to the second cell of a wide glyph writes the glyph again from its first cell.
    [DataRow("界QR", 1, "\x1b[1;1H界", "QR")]
    public void FullscreenGraphics_RepairWritesOnlyTheInvalidatedCells(string text, int damagedColumn, string expected, string untouched)
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(100, 26)));
        using var presenter = new RepairPresenter { Columns = [damagedColumn] };
        var app = CreateApp(new TextBlock(text), terminal, presenter);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        presenter.Repair = true;
        app.RequestGraphicsRender();
        driver.Tick();

        var sequence = WithoutStyles(output.ToString());
        Assert.IsTrue(presenter.Invalidated);
        Assert.Contains(expected, sequence);
        foreach (var glyph in untouched)
        {
            Assert.DoesNotContain(glyph.ToString(), sequence);
        }

        Assert.DoesNotContain(ClearScreen, sequence);
        // The request is refused once the text of the frame is written.
        Assert.AreEqual(1, presenter.PresentCalls);
        Assert.IsFalse(presenter.InvalidatedDuringOutput);

        // The repair is done: the next frame has nothing to write for these cells.
        output.GetStringBuilder().Clear();
        presenter.Repair = false;
        app.RequestGraphicsRender();
        driver.Tick();
        Assert.DoesNotContain(text[..1], WithoutStyles(output.ToString()));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(60)]
    public void FullscreenGraphics_RepairLeavesTheCellsBetweenTwoRepairs(int gapLength)
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(80, 10)));
        var gap = new string('-', gapLength);
        using var presenter = new RepairPresenter { Columns = [0, gapLength + 1] };
        var app = CreateApp(new TextBlock($"A{gap}Z"), terminal, presenter);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        presenter.Repair = true;
        app.RequestGraphicsRender();
        driver.Tick();

        // The cells of the gap can be under a graphic that is still displayed: they are not written.
        var sequence = WithoutStyles(output.ToString());
        Assert.Contains("\x1b[1;1HA", sequence);
        Assert.Contains($"\x1b[1;{gapLength + 2}HZ", sequence);
        Assert.DoesNotContain("-", sequence);
        Assert.DoesNotContain(ClearScreen, sequence);
    }

    [TestMethod]
    public void FullscreenGraphics_RepairIsWrittenWhenThePresenterHasNoOutput()
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(40, 10)));
        using var presenter = new RepairPresenter { Columns = [1], HasOutput = false };
        var app = CreateApp(new TextBlock("QRST"), terminal, presenter);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        presenter.Repair = true;
        app.RequestGraphicsRender();
        driver.Tick();

        Assert.Contains("\x1b[1;2HR", WithoutStyles(output.ToString()));
        Assert.AreEqual(0, presenter.PresentCalls);
    }

    [TestMethod]
    public void FullscreenGraphics_RepairClipsAnAreaLargerThanTheViewport()
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(8, 2)));
        using var presenter = new RepairPresenter { Area = new Rectangle(1, -5, int.MaxValue, int.MaxValue) };
        var app = CreateApp(new TextBlock("QRST"), terminal, presenter);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        presenter.Repair = true;
        app.RequestGraphicsRender();
        driver.Tick();

        var sequence = WithoutStyles(output.ToString());
        Assert.Contains("\x1b[1;2HRST", sequence);
        Assert.DoesNotContain("Q", sequence);
    }

    [TestMethod]
    public void TextDiff_WithoutRepair_WritesOneSpanPerRow()
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(40, 10)));
        var text = new TextBlock("A------Z");
        var app = CreateApp(text, terminal, presenter: null);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        text.Text = "B------Y";
        driver.Tick();

        // Moving the cursor over the unchanged cells would cost more than writing them.
        Assert.Contains("\x1b[1;1HB------Y", WithoutStyles(output.ToString()));
    }

    [TestMethod]
    [DataRow(TerminalHostKind.Fullscreen)]
    [DataRow(TerminalHostKind.Inline)]
    public void GraphicsPresenter_ReportsClearAndInvalidationByHost(TerminalHostKind hostKind)
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(40, 10)));
        using var presenter = new RepairPresenter { Columns = [0], Repair = true };
        var app = new TerminalApp(new TextBlock("Text"), terminal, new TerminalAppOptions { HostKind = hostKind, GraphicsPresenter = presenter });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        var fullscreen = hostKind == TerminalHostKind.Fullscreen;
        Assert.AreEqual(fullscreen, presenter.WillClearTextScreen);
        Assert.AreEqual(fullscreen, output.ToString().Contains(ClearScreen));
        Assert.AreEqual(fullscreen, presenter.Invalidated);
        Assert.IsFalse(presenter.InvalidatedDuringOutput);

        output.GetStringBuilder().Clear();
        app.RequestGraphicsRender();
        driver.Tick();
        Assert.IsFalse(presenter.WillClearTextScreen);
        Assert.DoesNotContain(ClearScreen, output.ToString());

        output.GetStringBuilder().Clear();
        driver.Resize(50, 12);
        Assert.AreEqual(fullscreen, presenter.WillClearTextScreen);
        Assert.AreEqual(fullscreen, output.ToString().Contains(ClearScreen));
    }

    [TestMethod]
    public void RequestFullRender_FromThePresenter_ClearsTheNextFrameOnly()
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(40, 10)));
        using var presenter = new RepairPresenter();
        var app = CreateApp(new TextBlock("Text"), terminal, presenter);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        presenter.RequestFullRender = true;
        app.RequestGraphicsRender();
        driver.Tick();

        // The frame being rendered keeps what the presenter was told about it.
        Assert.IsFalse(presenter.WillClearTextScreen);
        Assert.DoesNotContain(ClearScreen, output.ToString());

        output.GetStringBuilder().Clear();
        presenter.RequestFullRender = false;
        driver.Tick();
        Assert.IsTrue(presenter.WillClearTextScreen);
        Assert.Contains(ClearScreen, output.ToString());
        Assert.Contains("Text", output.ToString());
    }

    // Removes the SGR sequences, so that a glyph follows the cursor position it is written at.
    private static string WithoutStyles(string output) => System.Text.RegularExpressions.Regex.Replace(output, "\x1b\\[[0-9;]*m", string.Empty);

    private static TerminalApp CreateApp(Visual root, TerminalInstance terminal, RepairPresenter? presenter)
        => new(root, terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen, GraphicsPresenter = presenter });

    private sealed class RepairPresenter : IBufferedTerminalGraphicsPresenter
    {
        public bool Repair { get; set; }

        public int[] Columns { get; init; } = [];

        public Rectangle? Area { get; init; }

        public bool HasOutput { get; init; } = true;

        public bool RequestFullRender { get; set; }

        public bool Invalidated { get; private set; }

        public bool WillClearTextScreen { get; private set; }

        public bool InvalidatedDuringOutput { get; private set; }

        public int PresentCalls { get; private set; }

        public TerminalGraphicsCapabilities Capabilities { get; } = new();

        public bool HasPendingOutput(GraphicsCommandBuffer current, TerminalGraphicsPresentContext context)
        {
            WillClearTextScreen = context.WillClearTextScreen;
            if (RequestFullRender)
            {
                context.App.RequestFullRender();
            }

            if (!Repair)
            {
                return false;
            }

            foreach (var column in Columns)
            {
                Invalidated = context.TryInvalidateText(new Rectangle(column, 0, 1, 1));
            }

            if (Area is { } area)
            {
                Invalidated = context.TryInvalidateText(area);
            }

            return HasOutput;
        }

        public ValueTask PresentAsync(GraphicsCommandBuffer current, TerminalGraphicsPresentContext context, AnsiWriter writer, CancellationToken cancellationToken = default)
        {
            PresentCalls++;
            InvalidatedDuringOutput = context.TryInvalidateText(new Rectangle(0, 0, 1, 1));
            return ValueTask.CompletedTask;
        }

        public ValueTask PresentAsync(GraphicsCommandBuffer current, TerminalGraphicsPresentContext context, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public void Reset() { }

        public void Dispose() { }
    }
}
