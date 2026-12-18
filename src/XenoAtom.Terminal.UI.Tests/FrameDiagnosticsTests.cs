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
        app.SetFrameDiagnosticsEnabled(true);
        driver.Tick();

        var completed = app.GetFrameDiagnostics();
        app.RequestFullRender();
        driver.Tick();

        Assert.AreEqual(completed, visual.Observed);
        Assert.IsGreaterThan(completed.Frame, app.GetFrameDiagnostics().Frame);
    }

    [TestMethod]
    public void FrameDiagnostics_OverlayAloneCollectsAndExposesLiveScreen()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(40, 10)));
        var app = new TerminalApp(new TextBlock("Live"), terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.SetNativeDebugOverlayVisible(true);
        driver.Tick();
        Assert.AreEqual(app.Screen.GetText(), driver.Screen.GetText());
        Assert.AreEqual(app.FrameVersion, app.GetFrameDiagnostics().Frame);
        app.SetNativeDebugOverlayVisible(false);
        Assert.AreEqual(default(TerminalFrameDiagnostics), app.GetFrameDiagnostics());
    }

    private sealed class Sampler : Visual
    {
        internal TerminalFrameDiagnostics Observed { get; private set; }

        protected override Layout.SizeHints MeasureCore(in Layout.LayoutConstraints constraints) =>
            Layout.SizeHints.Fixed(constraints.Clamp(new Size(10, 4)));

        protected override void RenderOverride(CellBuffer buffer)
        {
            Observed = App!.GetFrameDiagnostics();
        }
    }

    [TestMethod]
    public void FrameDiagnostics_CollectsWithoutOverlayAndReleasesCounters()
    {
        using var terminal = new TerminalInstance(new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 26)));
        var app = new TerminalApp(new TextBlock("Metrics"), terminal, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(app);
        driver.Start();
        app.SetFrameDiagnosticsEnabled(true);
        driver.Tick();

        var initial = app.GetFrameDiagnostics();
        Assert.IsGreaterThan(0L, initial.Frame);
        Assert.IsFalse(initial.NativeOverlayVisible);
        app.SetNativeDebugOverlayVisible(true);
        driver.Tick();
        Assert.IsGreaterThan(0, app.GetFrameDiagnostics().NativeOverlayBounds.Width);
        app.SetNativeDebugOverlayVisible(false);
        driver.Tick();
        Assert.IsGreaterThan(initial.Frame, app.GetFrameDiagnostics().Frame);
        Assert.AreEqual(default(Rectangle), app.GetFrameDiagnostics().NativeOverlayBounds);

        app.SetFrameDiagnosticsEnabled(false);
        Assert.AreEqual(default(TerminalFrameDiagnostics), app.GetFrameDiagnostics());
    }
}
