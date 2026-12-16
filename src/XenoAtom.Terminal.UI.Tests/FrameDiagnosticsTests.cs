// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Ansi;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Testing;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class FrameDiagnosticsTests
{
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
