// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Reflection;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Styling;
using XenoAtom.Terminal.UI.Testing;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class TerminalAppDriverTests
{
    [TestMethod]
    public void Screen_CopyRowReportsOccupiedWidthForClippedWideCells()
    {
        using var terminal = CreateTerminal(10, 4);
        var app = CreateApp(new ClippedWideCells(), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var row = new TerminalGlyphCell[driver.Screen.Width];
        driver.Screen.CopyRow(0, row);
        Assert.AreEqual("界", row[0].Rune.ToString());
        Assert.AreEqual(1, row[0].Width);
        driver.Screen.CopyRow(1, row);
        Assert.AreEqual("👩‍💻", row[0].Grapheme);
        Assert.AreEqual(1, row[0].Width);
    }

    private sealed class ClippedWideCells : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints) =>
            SizeHints.Fixed(constraints.Clamp(new Size(10, 4)));

        protected override void RenderOverride(Rendering.CellBuffer buffer)
        {
            buffer.PushClip(new Rectangle(0, 0, 1, 2));
            buffer.SetCell(0, 0, new System.Text.Rune(0x754C), default);
            buffer.WriteText(0, 1, "👩‍💻", default);
            buffer.PopClip();
        }
    }

    // Running-mode tests end on this cap if a regression keeps the loop from calling back or returning.
    private static readonly TimeSpan RunCap = TimeSpan.FromSeconds(30);

    [TestMethod]
    public void Screen_ReadsTheRenderedFrame()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var screen = driver.Screen;
        Assert.AreEqual(20, screen.Width);
        Assert.AreEqual(5, screen.Height);
        Assert.AreEqual("Hello", screen.GetLine(0).TrimEnd());
        Assert.AreEqual(20, screen.GetLine(0).Length, "Trailing spaces are kept.");
        Assert.HasCount(5, screen.GetText().Split('\n'));
        Assert.AreEqual("H", screen[0, 0].Text);
        Assert.AreEqual(" ", screen[5, 0].Text);
        Assert.IsFalse(screen[0, 0].IsWideContinuation);
    }

    [TestMethod]
    public void Screen_CopyRow_PreservesUnicodeWidthAndStyle()
    {
        using var terminal = CreateTerminal(24, 4);
        var app = CreateApp(new Markup("[bold red]A界e\u0301👩‍💻[/]"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var screen = driver.Screen;
        var row = new TerminalGlyphCell[screen.Width + 1];
        var untouched = new TerminalGlyphCell(new System.Text.Rune('#'), "tail", default, 7);
        row[^1] = untouched;
        screen.CopyRow(0, row);
        Assert.AreEqual((int)'A', row[0].Rune.Value);
        Assert.IsNull(row[0].Grapheme);
        Assert.AreEqual(1, row[0].Width);
        Assert.IsTrue(row[0].Style.TryGetForeground(out _), "The markup colors the text.");
        Assert.AreEqual("界", row[1].Rune.ToString());
        Assert.AreEqual(2, row[1].Width);
        Assert.AreEqual(0, row[2].Width);
        Assert.AreEqual("e\u0301", row[3].Grapheme);
        Assert.AreEqual("👩‍💻", row[4].Grapheme);
        Assert.AreEqual(untouched, row[^1]);
        for (var x = 0; x < screen.Width; x++)
        {
            Assert.AreEqual(screen[x, 0].Text, row[x].Grapheme ?? row[x].Rune.ToString());
            Assert.AreEqual(screen[x, 0].Style, row[x].Style);
        }
        Assert.ThrowsExactly<ArgumentException>(() => screen.CopyRow(0, row.AsSpan(0, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => screen.CopyRow(-1, row));
    }

    [TestMethod]
    public void LiveScreen_BorrowsCellBufferAndSharesTestingView()
    {
        using var terminal = CreateTerminal(24, 4);
        var app = CreateApp(new TextBlock("A界e\u0301👩‍💻"), terminal);
        using var driver = new TerminalAppDriver(app);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = app.Screen.Width);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = default(Rendering.ReadOnlyCellBuffer).Width);
        driver.Start();
        driver.Tick();

        var frame = app.Screen;
        Assert.AreEqual(driver.Screen.GetText(), frame.GetText());
        Assert.AreEqual(driver.Screen.GetLine(0), frame.GetLine(0));
        Assert.AreEqual(driver.Screen.FrameIndex, app.FrameIndex);
        var row = new TerminalGlyphCell[frame.Width];
        frame.CopyRow(0, row);
        for (var x = 0; x < row.Length; x++)
        {
            Assert.AreEqual(row[x], frame.GetCell(x, 0));
            Assert.AreEqual(driver.Screen[x, 0].Text, row[x].Grapheme ?? row[x].Rune.ToString());
        }
        var buffer = new Rendering.CellBuffer(24, 4);
        buffer.WriteText(0, 0, "A界e\u0301👩‍💻", default);
        buffer.AsReadOnly().CopyRow(0, row);
        Assert.AreEqual(2, row[1].Width);
        Assert.AreEqual(0, row[2].Width);
        Assert.AreEqual("e\u0301", row[3].Grapheme);
        Assert.AreEqual("👩‍💻", row[4].Grapheme);
        Assert.AreEqual(frame.GetLine(0), buffer.GetLine(0));
        Assert.AreEqual(frame.GetText(), buffer.GetText());
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                frame.CopyRow(0, row);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        thread.Start();
        thread.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(error);

        // A standalone buffer has no app dispatcher owner.
        var standalone = buffer.AsReadOnly();
        string? text = null;
        var reader = new Thread(() => text = standalone.GetLine(0));
        reader.Start();
        reader.Join();
        Assert.AreEqual(buffer.GetLine(0), text);
        var version = app.FrameIndex;
        driver.Resize(30, 6);
        Assert.AreEqual(30, app.Screen.Width);
        Assert.AreEqual(6, app.Screen.Height);
        Assert.AreNotEqual(version, app.FrameIndex);
    }

    [TestMethod]
    public void LiveScreen_RejectsViewsFromPreviousRenderPasses()
    {
        using var terminal = CreateTerminal(24, 4);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var first = app.Screen;
        app.RequestFullRender();
        driver.Tick();
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => _ = first.Width);
        Assert.Contains("stale", exception.Message);
        Assert.AreEqual(24, app.Screen.Width);
        Assert.AreEqual(24, driver.Screen.Width);

        var second = app.Screen;
        driver.Resize(30, 6);
        Assert.ThrowsExactly<InvalidOperationException>(() => second.GetCell(0, 0));
        Assert.AreEqual(30, app.Screen.Width);
        Assert.AreEqual(30, driver.Screen.Width);
    }

    [TestMethod]
    public void LiveScreen_CannotBeReadWhileAFrameIsRendered()
    {
        using var terminal = CreateTerminal(24, 4);
        var probe = new ScreenReadingVisual();
        var app = CreateApp(probe, terminal);
        using var driver = new TerminalAppDriver(app);
        Assert.AreEqual(0L, app.FrameIndex);
        driver.Start();
        driver.Tick();

        // The buffer a visual renders into is not a frame yet.
        Assert.IsInstanceOfType<InvalidOperationException>(probe.AcquireError);
        Assert.Contains("while a frame is being rendered", probe.AcquireError.Message);
        Assert.IsGreaterThan(0L, app.FrameIndex);

        // Nor is a view taken before the pass readable during it.
        probe.Retained = app.Screen;
        app.RequestFullRender();
        driver.Tick();
        Assert.IsInstanceOfType<InvalidOperationException>(probe.RetainedError);
        Assert.AreEqual(24, app.Screen.Width);
    }

    [TestMethod]
    public void LiveScreen_IsReadableAgainAfterAFailedRenderPass()
    {
        using var terminal = CreateTerminal(24, 4);
        var probe = new ScreenReadingVisual();
        var app = CreateApp(probe, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        probe.Fail = true;
        app.RequestFullRender();
        Assert.ThrowsExactly<NotSupportedException>(driver.Tick);

        Assert.AreEqual(24, app.Screen.Width);
    }

    [TestMethod]
    public void CellBuffer_GetCellAndCopyRow_DoNotAllocateForWideAndGraphemeCells()
    {
        var buffer = new CellBuffer(24, 1);
        buffer.WriteText(0, 0, "A界e\u0301👩‍💻𝄞", default);
        var view = buffer.AsReadOnly();
        var row = new TerminalGlyphCell[view.Width];
        var widths = Scan(view, row);

        var before = GC.GetAllocatedBytesForCurrentThread();
        widths += Scan(view, row);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(2 * 1000 * view.Width, widths, "Every column is counted once, by the glyph that occupies it.");
        Assert.AreEqual("👩‍💻", row[4].Grapheme);
        Assert.AreEqual(0x1D11E, row[6].Rune.Value);

        static int Scan(ReadOnlyCellBuffer view, TerminalGlyphCell[] row)
        {
            var widths = 0;
            for (var i = 0; i < 1000; i++)
            {
                view.CopyRow(0, row);
                for (var x = 0; x < view.Width; x++)
                {
                    widths += view.GetCell(x, 0).Width;
                }
            }

            return widths;
        }
    }

    private sealed class ScreenReadingVisual : Visual
    {
        public Exception? AcquireError { get; private set; }

        public ReadOnlyCellBuffer? Retained { get; set; }

        public Exception? RetainedError { get; private set; }

        public bool Fail { get; set; }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) =>
            SizeHints.Fixed(constraints.Clamp(new Size(10, 2)));

        protected override void RenderOverride(CellBuffer buffer)
        {
            if (Fail)
            {
                throw new NotSupportedException("Render failure requested by the test.");
            }

            try
            {
                _ = App!.Screen;
            }
            catch (Exception exception)
            {
                AcquireError = exception;
            }

            if (Retained is { } retained)
            {
                try
                {
                    _ = retained.Width;
                }
                catch (Exception exception)
                {
                    RetainedError = exception;
                }
            }
        }
    }

    [TestMethod]
    public void Screen_CopyRow_DoesNotAllocateAfterWarmup()
    {
        using var terminal = CreateTerminal(160, 50);
        var content = new VStack([.. Enumerable.Range(0, 50).Select(_ => new TextBlock(new string('A', 160)))]);
        var app = CreateApp(content, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        var row = new TerminalGlyphCell[160];
        Scan(app, row);
        ScanTestingView(driver.Screen, row);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Scan(app, row);
        ScanTestingView(driver.Screen, row);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual((int)'A', row[0].Rune.Value);

        static void Scan(TerminalApp app, TerminalGlyphCell[] row)
        {
            for (var frame = 0; frame < 100; frame++)
            {
                var screen = app.Screen;
                for (var y = 0; y < 50; y++)
                {
                    screen.CopyRow(y, row);
                }
            }
        }

        static void ScanTestingView(TerminalScreen screen, TerminalGlyphCell[] row)
        {
            for (var frame = 0; frame < 100; frame++)
            {
                for (var y = 0; y < 50; y++)
                {
                    screen.CopyRow(y, row);
                }
            }
        }
    }

    [TestMethod]
    public void Screen_FrameIndex_AdvancesWhenOnlyTheCaretMoves()
    {
        using var terminal = CreateTerminal(20, 5);
        var textBox = new TextBox("Hello") { CaretIndex = 0 };
        var app = CreateApp(textBox, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var cursor = (ICursorProvider)textBox;
        Assert.IsTrue(cursor.TryGetCursorCell(out var beforeX, out var beforeY));
        var beforeFrame = driver.Screen.FrameIndex;
        var beforeText = driver.Screen.GetText();

        textBox.CaretIndex = 1;
        driver.Tick();

        Assert.IsTrue(cursor.TryGetCursorCell(out var afterX, out var afterY));
        Assert.AreEqual(beforeX + 1, afterX);
        Assert.AreEqual(beforeY, afterY);
        Assert.AreEqual(beforeText, driver.Screen.GetText());
        Assert.IsGreaterThan(beforeFrame, driver.Screen.FrameIndex);
    }

    [TestMethod]
    public void Screen_FrameIndex_ChangesAfterResize()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var version = driver.Screen.FrameIndex;
        driver.Resize(30, 7);

        Assert.AreNotEqual(version, driver.Screen.FrameIndex);
        Assert.AreEqual(30, driver.Screen.Width);
        Assert.AreEqual(7, driver.Screen.Height);
    }

    [TestMethod]
    public void Screen_BeforeTheFirstFrame_Throws()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => _ = driver.Screen.Width);
        Assert.AreEqual("No frame has been rendered yet. Call Tick() or Render() on the driver first.", exception.Message);
        Assert.AreEqual(0L, driver.Screen.FrameIndex);
        Assert.AreEqual("<no frame rendered>", driver.Screen.ToString());
    }

    [TestMethod]
    public void Screen_ToString_OnAnotherThread_DoesNotThrow()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        StringAssert.Contains(driver.Screen.ToString(), "Hello");

        string? text = null;
        var thread = new Thread(() => text = driver.Screen.ToString());
        thread.Start();
        thread.Join();

        Assert.AreEqual("<TerminalScreen: read it on the app's UI thread>", text);
    }

    [TestMethod]
    public void Screen_ReportsCellStyles()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hi").Style(TextBlockStyle.Default with { Foreground = Colors.Red }), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        Assert.IsTrue(driver.Screen[0, 0].Style.TryGetForeground(out var foreground));
        Assert.AreEqual(Colors.Red, foreground);
    }

    [TestMethod]
    public void Screen_ReportsWideGlyphs()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("\U0001F600x"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var screen = driver.Screen;
        Assert.AreEqual("\U0001F600", screen[0, 0].Text);
        Assert.IsFalse(screen[0, 0].IsWideContinuation);
        Assert.AreEqual(" ", screen[1, 0].Text);
        Assert.IsTrue(screen[1, 0].IsWideContinuation);
        Assert.AreEqual("x", screen[2, 0].Text);
        Assert.StartsWith("\U0001F600x", screen.GetLine(0));
    }

    [TestMethod]
    public void Screen_ReturnsMultiCodePointGraphemesWhole()
    {
        const string family = "\U0001F468‍\U0001F469‍\U0001F467";
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock(family + "x"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var screen = driver.Screen;
        Assert.AreEqual(family, screen[0, 0].Text);
        Assert.IsTrue(screen[1, 0].IsWideContinuation);
        Assert.AreEqual("x", screen[2, 0].Text);
        Assert.StartsWith(family + "x", screen.GetLine(0));
    }

    [TestMethod]
    public void Screen_InInlineMode_CoversTheLiveRegionOnly()
    {
        using var terminal = CreateTerminal(20, 10);
        var app = new TerminalApp(new TextBlock("Hello"), terminal, new TerminalAppOptions
        {
            HostKind = TerminalHostKind.Inline,
            TimeProvider = new ManualTimeProvider(),
        });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        Assert.AreEqual(20, driver.Screen.Width);
        Assert.AreEqual(1, driver.Screen.Height, "The live region is one row high, not the terminal's 10 rows.");
        Assert.AreEqual("Hello", driver.Screen.GetLine(0).TrimEnd());
    }

    [TestMethod]
    public void Render_RendersAFrame()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();

        driver.Render();
        Assert.AreEqual("Hello", driver.Screen.GetLine(0).TrimEnd());

        driver.Render();
        Assert.AreEqual("Hello", driver.Screen.GetLine(0).TrimEnd());
    }

    [TestMethod]
    public void SendText_TypesIntoTheFocusedTextBox()
    {
        var text = new State<string?>(string.Empty);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBox().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendText("abc");

        Assert.AreEqual("abc", text.Value);
        StringAssert.Contains(driver.Screen.GetText(), "abc");
    }

    [TestMethod]
    public void SendText_ControlCharacters_AreSentAsTheirKeys()
    {
        var probe = new InputProbe();
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(probe, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendText("ab\ncd\t\b\x1b");

        CollectionAssert.AreEqual(
            new[]
            {
                "key:Unknown:a", "key:Unknown:b", "text:ab",
                "key:Enter:\r",
                "key:Unknown:c", "key:Unknown:d", "text:cd",
                "key:Tab:\t", "key:Backspace:\b", "key:Escape:\x1b",
            },
            probe.Events);
    }

    [TestMethod]
    public void SendText_WithANewLine_TypesTwoLinesInATextArea()
    {
        var text = new State<string?>(string.Empty);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextArea().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendText("ab\ncd");

        Assert.AreEqual("ab\ncd", text.Value?.ReplaceLineEndings("\n"));
    }

    [TestMethod]
    public void SendKey_Space_TypesASpace()
    {
        var text = new State<string?>(string.Empty);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBox().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendText("a");
        driver.SendKey(TerminalKey.Space);
        driver.SendText("b");

        Assert.AreEqual("a b", text.Value);
    }

    [TestMethod]
    public void SendKey_Tab_MovesFocus()
    {
        var first = new TextBox();
        var second = new TextBox();
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new VStack(first, second), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        Assert.AreSame(first, app.FocusedElement);

        driver.SendKey(TerminalKey.Tab);

        Assert.AreSame(second, app.FocusedElement);
    }

    [TestMethod]
    public void SendKey_CtrlLetter_IsAControlCharacter_NotText()
    {
        var probe = new InputProbe();
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(probe, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendKey('a', TerminalModifiers.Ctrl);
        CollectionAssert.AreEqual(new[] { $"key:Unknown:{TerminalChar.CtrlA}" }, probe.Events);
        Assert.AreEqual(TerminalModifiers.Ctrl, probe.LastModifiers);

        probe.Events.Clear();
        driver.SendKey('a');
        CollectionAssert.AreEqual(new[] { "key:Unknown:a", "text:a" }, probe.Events);
    }

    [TestMethod]
    public void SendKey_Unknown_Throws()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();

        Assert.ThrowsExactly<ArgumentException>(() => driver.SendKey(TerminalKey.Unknown));
    }

    [TestMethod]
    public void SendKey_DefaultExitGesture_RequestsStop()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        Assert.IsFalse(driver.IsStopRequested);

        // The default fullscreen exit gesture is Ctrl+Q.
        driver.SendKey('q', TerminalModifiers.Ctrl);

        Assert.IsTrue(driver.IsStopRequested);
    }

    [TestMethod]
    public void SendPaste_PastesIntoTheFocusedTextBox()
    {
        var text = new State<string?>(string.Empty);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBox().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendPaste("pasted");

        Assert.AreEqual("pasted", text.Value);
    }

    [TestMethod]
    public void SendRaw_TypedCharacters_AreDecodedIntoKeyAndTextEvents()
    {
        var text = new State<string?>(string.Empty);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBox().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendRaw("abc");

        Assert.AreEqual("abc", text.Value);
        StringAssert.Contains(driver.Screen.GetText(), "abc");
    }

    [TestMethod]
    public void SendRaw_EscapeSequence_IsDecodedIntoTheKey()
    {
        var list = new ListBox<string>(["a", "b", "c"], selectedIndex: 0);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(list, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendRaw("\x1b[B"); // Down arrow
        Assert.AreEqual(1, list.SelectedIndex);

        driver.SendRaw("\x1b[A"); // Up arrow
        Assert.AreEqual(0, list.SelectedIndex);
    }

    [TestMethod]
    public void SendRaw_BracketedPaste_IsDecodedIntoAPasteEvent()
    {
        var text = new State<string?>(string.Empty);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBox().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendRaw("\x1b[200~pasted\x1b[201~");

        Assert.AreEqual("pasted", text.Value);
    }

    [TestMethod]
    public void SendRaw_LoneEscape_IsFlushedAsTheEscapeKey()
    {
        var probe = new InputProbe();
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(probe, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.SendRaw("\x1b");

        Assert.HasCount(1, probe.Events);
        Assert.StartsWith($"key:{TerminalKey.Escape}:", probe.Events[0]);
    }

    [TestMethod]
    public void SendRaw_SgrMouseClick_ActivatesTheButtonUnderTheMouse()
    {
        var clicks = 0;
        var button = new Button("OK").Click(() => clicks++);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new VStack(new TextBlock("Title"), button), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        // SGR mouse reports are 1-based.
        var bounds = button.GetAbsoluteBounds();
        var x = bounds.X + 1;
        var y = bounds.Y + 1;
        driver.SendRaw($"\x1b[<0;{x};{y}M\x1b[<0;{x};{y}m");

        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void SendRaw_OutsideOfAStartOrRun_Throws()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);

        Assert.ThrowsExactly<InvalidOperationException>(() => driver.SendRaw("a"));
    }

    [TestMethod]
    public void Click_ActivatesTheButtonUnderTheMouse()
    {
        var clicks = 0;
        var button = new Button("OK").Click(() => clicks++);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new VStack(new TextBlock("Title"), button), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var bounds = button.GetAbsoluteBounds();
        driver.Click(bounds.X, bounds.Y);

        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void DoubleClick_DeliversExactlyOneDoubleClick()
    {
        var probe = new InputProbe();
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(probe, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.DoubleClick(1, 0);

        Assert.AreEqual(1, probe.DoubleClicks);
        Assert.AreEqual(2, probe.Presses - probe.DoubleClicks, "Two button downs, then the synthesized double click.");
    }

    [TestMethod]
    public void TwoClicks_OnAdjacentRows_AreADoubleClick()
    {
        var probe = new InputProbe();
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(probe, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.Click(1, 0);
        driver.Click(1, 1);

        Assert.AreEqual(1, probe.DoubleClicks, "The terminal treats downs within one cell and 500 ms as a double click.");
    }

    [TestMethod]
    public void Wheel_ScrollsTheControlUnderTheMouse()
    {
        var list = new ListBox<string>(["a", "b", "c", "d"], selectedIndex: 0);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(list, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var bounds = list.GetAbsoluteBounds();
        driver.Wheel(bounds.X, bounds.Y, -1);
        Assert.AreEqual(1, list.SelectedIndex, "A negative delta scrolls down.");

        driver.Wheel(bounds.X, bounds.Y, 1);
        Assert.AreEqual(0, list.SelectedIndex, "A positive delta scrolls up.");
    }

    [TestMethod]
    public void Resize_ChangesTheScreenSize()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        driver.Resize(30, 6);

        Assert.AreEqual(30, driver.Screen.Width);
        Assert.AreEqual(6, driver.Screen.Height);
        Assert.AreEqual("Hello", driver.Screen.GetLine(0).TrimEnd());
    }

    [TestMethod]
    public void Tick_WithAdvance_DrivesTimeBasedControls()
    {
        var spinner = new Spinner();
        spinner.Style(new SpinnerStyle("Test", TimeSpan.FromMilliseconds(100), "a", "b") { TextStyle = TextStyle.None });
        using var terminal = CreateTerminal(10, 3);
        var app = CreateApp(spinner, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        Assert.AreEqual("a", driver.Screen[0, 0].Text);

        driver.Tick(TimeSpan.FromMilliseconds(150));
        Assert.AreEqual("b", driver.Screen[0, 0].Text);

        // 250 ms after the start: frame 2.
        driver.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual("a", driver.Screen[0, 0].Text);
    }

    [TestMethod]
    public void Tick_WithALargeAdvance_CatchesUpSkippedFrames()
    {
        var spinner = new Spinner();
        spinner.Style(new SpinnerStyle("Test", TimeSpan.FromMilliseconds(100), "a", "b", "c", "d") { TextStyle = TextStyle.None });
        using var terminal = CreateTerminal(10, 3);
        var app = CreateApp(spinner, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        Assert.AreEqual("a", driver.Screen[0, 0].Text);

        // Frame 0 is due again at 100 ms; at 350 ms, 1 + (350 - 100) / 100 = 3 steps have elapsed: frame 3, not frame 1.
        driver.Tick(TimeSpan.FromMilliseconds(350));
        Assert.AreEqual("d", driver.Screen[0, 0].Text);
    }

    [TestMethod]
    public void TickUntil_StopsWhenTheConditionHolds_AndTimesOutOtherwise()
    {
        var spinner = new Spinner();
        spinner.Style(new SpinnerStyle("Test", TimeSpan.FromMilliseconds(100), "a", "b") { TextStyle = TextStyle.None });
        using var terminal = CreateTerminal(10, 3);
        var app = CreateApp(spinner, terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();

        driver.TickUntil(() => driver.Screen[0, 0].Text == "b", TimeSpan.FromMilliseconds(30), maxFrames: 10);
        Assert.AreEqual("b", driver.Screen[0, 0].Text);

        Assert.ThrowsExactly<TimeoutException>(() => driver.TickUntil(() => false, maxFrames: 3));
    }

    [TestMethod]
    public void Run_InvokesTheCallbackAfterEachFrame_AndStopsWhenItReturnsFalse()
    {
        var frames = 0;
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        using var cap = new CancellationTokenSource(RunCap);

        driver.Run(d =>
        {
            frames++;
            Assert.AreEqual("Hello", d.Screen.GetLine(0).TrimEnd());
            return frames < 3;
        }, cap.Token);

        Assert.AreEqual(3, frames);
    }

    [TestMethod]
    public void Run_InputFromTheCallback_IsProcessedByTheLoop()
    {
        var text = new State<string?>(string.Empty);
        var frames = 0;
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBox().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        using var cap = new CancellationTokenSource(RunCap);

        driver.Run(d =>
        {
            frames++;
            if (frames == 1)
            {
                d.SendText("hi");
                return true;
            }

            return text.Value != "hi" && frames < 100;
        }, cap.Token);

        Assert.AreEqual("hi", text.Value);
    }

    [TestMethod]
    public void Run_Twice_ThenStart_TheAppCanBeDrivenAgain()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        using var cap = new CancellationTokenSource(RunCap);

        var firstFrames = 0;
        driver.Run(_ => ++firstFrames < 3, cap.Token);
        var secondFrames = 0;
        driver.Run(_ => ++secondFrames < 3, cap.Token);

        Assert.AreEqual(3, firstFrames);
        Assert.AreEqual(3, secondFrames);
        Assert.IsFalse(driver.IsStopRequested, "Ending a driver run does not stop the app.");

        driver.Start();
        driver.Tick();
        Assert.AreEqual("Hello", driver.Screen.GetLine(0).TrimEnd());
    }

    [TestMethod]
    public void Run_FromASecondDriver_WhileRunning_Throws_AndTheFirstRunContinues()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        using var cap = new CancellationTokenSource(RunCap);
        Exception? secondError = null;
        var secondCallbacks = 0;
        var frames = 0;

        driver.Run(_ =>
        {
            frames++;
            if (frames == 1)
            {
                var thread = new Thread(() =>
                {
                    try
                    {
                        new TerminalAppDriver(app).Run(_ =>
                        {
                            Interlocked.Increment(ref secondCallbacks);
                            return false;
                        }, cap.Token);
                    }
                    catch (Exception ex)
                    {
                        secondError = ex;
                    }
                });
                thread.Start();
                thread.Join();
            }

            return frames < 5;
        }, cap.Token);

        Assert.IsInstanceOfType<InvalidOperationException>(secondError);
        Assert.AreEqual("The app is already running.", secondError.Message);
        Assert.AreEqual(0, secondCallbacks);
        Assert.AreEqual(5, frames, "The first run's callback keeps firing.");
    }

    [TestMethod]
    public void Run_WhenTheCallbackThrows_RethrowsAndReleasesTheApp()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        using var cap = new CancellationTokenSource(RunCap);

        var error = Assert.ThrowsExactly<NotSupportedException>(() => driver.Run(_ => throw new NotSupportedException("boom"), cap.Token));
        Assert.AreEqual("boom", error.Message);

        var hook = typeof(TerminalApp).GetField("_frameCompleted", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(hook);
        Assert.IsNull(hook.GetValue(app), "The frame hook is cleared when the run ends.");

        driver.Start();
        driver.Tick();
        Assert.AreEqual("Hello", driver.Screen.GetLine(0).TrimEnd());
    }

    [TestMethod]
    public void Run_EndsWhenTheTokenIsCanceled()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        using var cap = new CancellationTokenSource(RunCap);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cap.Token);
        var frames = 0;

        driver.Run(_ =>
        {
            if (++frames == 3)
            {
                cts.Cancel();
            }

            return true;
        }, cts.Token);

        Assert.AreEqual(3, frames);
        Assert.IsFalse(cap.IsCancellationRequested);
    }

    [TestMethod]
    public void Start_Twice_Throws_AndTick_BeforeStart_Throws()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);

        Assert.ThrowsExactly<InvalidOperationException>(driver.Tick);

        driver.Start();
        Assert.ThrowsExactly<InvalidOperationException>(driver.Start);
    }

    [TestMethod]
    public void Stop_ThenStart_DrivesTheAppAgain()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        driver.Stop();

        Assert.ThrowsExactly<InvalidOperationException>(driver.Tick);

        driver.Start();
        driver.Tick();
        Assert.AreEqual("Hello", driver.Screen.GetLine(0).TrimEnd());
    }

    [TestMethod]
    public void Input_OutsideOfAStartOrRun_Throws()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        using var driver = new TerminalAppDriver(app);

        var error = Assert.ThrowsExactly<InvalidOperationException>(() => driver.SendText("a"));
        Assert.AreEqual("The driver is not started or running.", error.Message);
        Assert.ThrowsExactly<InvalidOperationException>(() => driver.Click(0, 0));
        Assert.IsFalse(driver.Backend.TryReadEvent(out _), "Nothing was queued.");
    }

    [TestMethod]
    public void Calls_FromAnotherThread_Throw_WithoutSideEffects()
    {
        var text = new State<string?>(string.Empty);
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBox().Text(text), terminal);
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        var errors = new List<Exception>();
        var thread = new Thread(() =>
        {
            foreach (var action in new Action[] { () => driver.SendText("x"), driver.Tick, () => driver.Tick(TimeSpan.FromSeconds(1)), driver.Stop, driver.Dispose })
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }
        });
        thread.Start();
        thread.Join();

        Assert.HasCount(5, errors);
        foreach (var error in errors)
        {
            Assert.IsInstanceOfType<InvalidOperationException>(error);
        }

        driver.Tick();
        Assert.AreEqual(string.Empty, text.Value, "The text was not typed.");
        driver.SendText("y");
        Assert.AreEqual("y", text.Value, "The driver is still started and not disposed.");
    }

    [TestMethod]
    public void Dispose_EndsTheRun_SoTheAppCanBeDrivenAgain()
    {
        using var terminal = CreateTerminal(20, 5);
        var app = CreateApp(new TextBlock("Hello"), terminal);
        var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();
        driver.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(driver.Start);
        Assert.ThrowsExactly<ObjectDisposedException>(() => driver.SendText("a"));
        Assert.ThrowsExactly<ObjectDisposedException>(() => driver.SendKey(TerminalKey.Enter));
        Assert.ThrowsExactly<ObjectDisposedException>(driver.Tick);

        using var second = new TerminalAppDriver(app);
        second.Start();
        second.Tick();
        Assert.AreEqual("Hello", second.Screen.GetLine(0).TrimEnd());
    }

    private static TerminalInstance CreateTerminal(int width, int height)
        => new(new InMemoryTerminalBackend(new TerminalSize(width, height)));

    // A clock that only moves through the driver, so no real time leaks into the tests.
    private static TerminalApp CreateApp(Visual root, TerminalInstance terminal)
        => new(root, terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen, TimeProvider = new ManualTimeProvider() });

    private sealed class InputProbe : Visual
    {
        public InputProbe()
        {
            Focusable = true;
        }

        public List<string> Events { get; } = new();

        public TerminalModifiers LastModifiers { get; private set; }

        public int Presses { get; private set; }

        public int DoubleClicks { get; private set; }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(constraints.Clamp(new Size(10, 3)));

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.RoutingPhase == RoutingPhase.Bubble)
            {
                Events.Add($"key:{e.Key}:{e.Char}");
                LastModifiers = e.Modifiers;
            }
        }

        protected override void OnTextInput(TextInputEventArgs e)
        {
            if (e.RoutingPhase == RoutingPhase.Bubble)
            {
                Events.Add($"text:{e.Text}");
            }
        }

        protected override void OnPointerPressed(PointerEventArgs e)
        {
            if (e.RoutingPhase != RoutingPhase.Bubble)
            {
                return;
            }

            Presses++;
            if (e.ClickCount == 2)
            {
                DoubleClicks++;
            }
        }
    }
}
