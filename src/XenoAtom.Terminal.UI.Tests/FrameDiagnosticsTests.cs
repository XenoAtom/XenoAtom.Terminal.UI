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
public sealed class FrameDiagnosticsTests
{
    [TestMethod]
    public void FrameDiagnostics_RenderCallbackSeesLastCompletedFrame()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(40, 10)));
        var visual = new Sampler();
        var app = new TerminalApp(visual, terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.IsFrameDiagnosticsEnabled = true;
        driver.Tick();

        var completed = app.GetFrameDiagnostics();
        app.RequestFullRender();
        driver.Tick();

        Assert.AreEqual(completed, visual.Observed);
        Assert.IsGreaterThan(completed.FrameIndex, app.GetFrameDiagnostics().FrameIndex);
    }

    [TestMethod]
    public void FrameDiagnostics_OverlayAloneCollectsAndExposesLiveScreen()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(40, 10)));
        var app = new TerminalApp(new TextBlock("Live"), terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.IsDebugOverlayVisible = true;
        driver.Tick();
        Assert.IsTrue(app.IsDebugOverlayVisible);
        Assert.IsFalse(app.IsFrameDiagnosticsEnabled);
        Assert.IsGreaterThan(0, app.GetFrameDiagnostics().DebugOverlayBounds.Width);
        // The overlay is composited for the terminal only: the frame keeps the scene.
        Assert.StartsWith("Live", app.Screen.GetText());
        Assert.DoesNotContain("FPS", app.Screen.GetText());
        Assert.AreEqual(app.Screen.GetText(), driver.Screen.GetText());
        Assert.AreEqual(app.FrameIndex, app.GetFrameDiagnostics().FrameIndex);
        app.IsDebugOverlayVisible = false;
        Assert.AreEqual(default(TerminalFrameDiagnostics), app.GetFrameDiagnostics());
    }

    [TestMethod]
    public void FrameDiagnostics_ReportTheFirstFrameWhenEnabledBeforeTheAppStarts()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(40, 10)));
        var app = new TerminalApp(new TextBlock("Metrics"), terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        app.IsFrameDiagnosticsEnabled = true;
        Assert.IsTrue(app.IsFrameDiagnosticsEnabled);
        Assert.AreEqual(default(TerminalFrameDiagnostics), app.GetFrameDiagnostics());
        driver.Start();
        driver.Tick();

        var diagnostics = app.GetFrameDiagnostics();
        Assert.AreEqual(app.FrameIndex, diagnostics.FrameIndex);
        Assert.AreEqual(40 * 10, diagnostics.DiffCellsTouched, "The first frame writes every cell.");
        Assert.IsGreaterThan(0, diagnostics.DiffOutputChars);
        Assert.IsGreaterThanOrEqualTo(TimeSpan.Zero, diagnostics.RenderDuration);
        Assert.AreEqual(default(Rectangle), diagnostics.DebugOverlayBounds);
    }

    [TestMethod]
    public void FrameDiagnostics_ToggleGestureAndPropertyAgree()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 26)));
        var app = new TerminalApp(new TextBlock("Metrics"), terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.IsFrameDiagnosticsEnabled = true;
        driver.Tick();

        driver.SendKey(TerminalKey.F12);
        driver.Tick();
        Assert.IsTrue(app.IsDebugOverlayVisible);
        Assert.IsGreaterThan(0, app.GetFrameDiagnostics().DebugOverlayBounds.Width);

        driver.SendKey(TerminalKey.F12);
        driver.Tick();
        Assert.IsFalse(app.IsDebugOverlayVisible);
        // Hiding the overlay keeps the collection that was asked for explicitly.
        Assert.IsTrue(app.IsFrameDiagnosticsEnabled);
        Assert.AreEqual(app.FrameIndex, app.GetFrameDiagnostics().FrameIndex);
        Assert.AreEqual(default(Rectangle), app.GetFrameDiagnostics().DebugOverlayBounds);
    }

    [TestMethod]
    public void FrameDiagnostics_OverlayTooLargeForTheFrameReportsNoBounds()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(40, 10)));
        // An inline app is as tall as its content: one row cannot hold the overlay.
        var app = new TerminalApp(new TextBlock("Inline"), terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Inline });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.IsDebugOverlayVisible = true;
        driver.Tick();

        Assert.IsTrue(app.IsDebugOverlayVisible);
        Assert.AreEqual(app.FrameIndex, app.GetFrameDiagnostics().FrameIndex);
        Assert.AreEqual(default(Rectangle), app.GetFrameDiagnostics().DebugOverlayBounds);
    }

    [TestMethod]
    public void FrameDiagnostics_DisabledDuringAFrameStayEmpty()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(40, 10)));
        var visual = new Sampler();
        var app = new TerminalApp(visual, terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.IsFrameDiagnosticsEnabled = true;
        driver.Tick();
        Assert.AreNotEqual(default(TerminalFrameDiagnostics), app.GetFrameDiagnostics());

        visual.DisableDiagnostics = true;
        app.RequestFullRender();
        driver.Tick();

        Assert.IsFalse(app.IsFrameDiagnosticsEnabled);
        Assert.AreEqual(default(TerminalFrameDiagnostics), app.GetFrameDiagnostics());
    }

    private sealed class Sampler : Visual
    {
        internal TerminalFrameDiagnostics Observed { get; private set; }

        internal bool DisableDiagnostics { get; set; }

        protected override Layout.SizeHints MeasureCore(in Layout.LayoutConstraints constraints) =>
            Layout.SizeHints.Fixed(constraints.Clamp(new Size(10, 4)));

        protected override void RenderOverride(CellBuffer buffer)
        {
            Observed = App!.GetFrameDiagnostics();
            if (DisableDiagnostics)
            {
                App.IsFrameDiagnosticsEnabled = false;
            }
        }
    }

    [TestMethod]
    public void FrameDiagnostics_CollectsWithoutOverlayAndReleasesCounters()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 26)));
        var app = new TerminalApp(new TextBlock("Metrics"), terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.IsFrameDiagnosticsEnabled = true;
        driver.Tick();

        var initial = app.GetFrameDiagnostics();
        Assert.IsGreaterThan(0L, initial.FrameIndex);
        Assert.IsFalse(app.IsDebugOverlayVisible);
        app.IsDebugOverlayVisible = true;
        driver.Tick();
        Assert.IsGreaterThan(0, app.GetFrameDiagnostics().DebugOverlayBounds.Width);
        app.IsDebugOverlayVisible = false;
        driver.Tick();
        Assert.IsGreaterThan(initial.FrameIndex, app.GetFrameDiagnostics().FrameIndex);
        Assert.AreEqual(default(Rectangle), app.GetFrameDiagnostics().DebugOverlayBounds);

        app.IsFrameDiagnosticsEnabled = false;
        Assert.AreEqual(default(TerminalFrameDiagnostics), app.GetFrameDiagnostics());
    }
}
