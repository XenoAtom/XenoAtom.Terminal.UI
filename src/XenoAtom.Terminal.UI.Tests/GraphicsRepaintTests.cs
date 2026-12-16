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
    [TestMethod]
    [DataRow("QQQQ", 0, "Q")]
    [DataRow("界QQ", 1, "界")]
    public void FullscreenGraphics_CanRepairUnchangedTextBeforeTheDiff(string text, int damagedColumn, string expected)
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(100, 26)));
        using var presenter = new RepairPresenter(damagedColumn);
        var app = new TerminalApp(new TextBlock(text), terminal, new TerminalAppOptions
        {
            HostKind = TerminalHostKind.Fullscreen,
            GraphicsPresenter = presenter
        });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        presenter.Repair = true;
        app.RequestGraphicsRender();
        driver.Tick();

        Assert.IsTrue(presenter.Invalidated);
        Assert.IsFalse(presenter.InvalidatedDuringOutput);
        Assert.Contains(expected, output.ToString());
        Assert.DoesNotContain("\x1b[2J", output.ToString());
    }

    [TestMethod]
    public void FullscreenGraphics_RepairsDisjointFootprintsInOneRow()
    {
        using var output = new StringWriter();
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(80, 10)));
        var gap = new string('-', 60);
        using var presenter = new RepairPresenter(0) { SecondColumn = gap.Length + 1 };
        var app = new TerminalApp(new TextBlock($"A{gap}Z"), terminal, new TerminalAppOptions
        {
            HostKind = TerminalHostKind.Fullscreen,
            GraphicsPresenter = presenter
        });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        driver.Tick();

        output.GetStringBuilder().Clear();
        presenter.Repair = true;
        app.RequestGraphicsRender();
        driver.Tick();

        var sequence = output.ToString();
        Assert.Contains("A", sequence);
        Assert.Contains("Z", sequence);
        Assert.DoesNotContain(gap, sequence);
        Assert.DoesNotContain("\x1b[2J", output.ToString());
    }

    private sealed class RepairPresenter(int damagedColumn) : IBufferedTerminalGraphicsPresenter
    {
        public bool Repair { get; set; }
        public int? SecondColumn { get; init; }
        public bool Invalidated { get; private set; }
        public bool InvalidatedDuringOutput { get; private set; }
        public TerminalGraphicsCapabilities Capabilities { get; } = new();

        public bool HasPendingOutput(GraphicsCommandBuffer current, TerminalGraphicsPresentContext context)
        {
            if (!Repair)
            {
                return false;
            }
            Invalidated = context.InvalidateText(new Rectangle(damagedColumn, 0, 1, 1));
            if (SecondColumn is { } second)
            {
                context.InvalidateText(new Rectangle(second, 0, 1, 1));
            }
            return true;
        }

        public ValueTask PresentAsync(GraphicsCommandBuffer current, TerminalGraphicsPresentContext context, AnsiWriter writer, CancellationToken cancellationToken = default)
        {
            InvalidatedDuringOutput = context.InvalidateText(new Rectangle(0, 0, 1, 1));
            return ValueTask.CompletedTask;
        }

        public ValueTask PresentAsync(GraphicsCommandBuffer current, TerminalGraphicsPresentContext context, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public void Reset() { }

        public void Dispose() { }
    }
}
