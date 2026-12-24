// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests that a change made while the app runs reaches the screen without the help of another change.
/// </summary>
[TestClass]
public sealed class LayoutInvalidationTests
{
    [TestMethod]
    public void ReplacingASlotOfAHeader_ShowsTheNewVisual()
    {
        var header = new Header { Left = new TextBlock("old") };
        using var app = new LayoutTestApp(new VStack(header));

        header.Left = new TextBlock("a longer text");
        app.Settle();

        Assert.Contains("a longer text", app.Row(0));
    }

    [TestMethod]
    public void ReplacingASlotOfAFooter_ShowsTheNewVisual()
    {
        var footer = new Footer { Left = new TextBlock("old") };
        using var app = new LayoutTestApp(new VStack(footer));

        footer.Left = new TextBlock("a longer text");
        app.Settle();

        Assert.Contains("a longer text", app.Row(0));
    }

    [TestMethod]
    public void ReplacingASlotOfAStatusBar_ShowsTheNewVisual()
    {
        var status = new StatusBar { LeftText = new TextBlock("old") };
        using var app = new LayoutTestApp(new VStack(status));

        status.LeftText = new TextBlock("a longer text");
        app.Settle();

        Assert.Contains("a longer text", app.Row(0));
    }

    [TestMethod]
    public void ClearingASlotOfAHeader_RemovesTheVisual()
    {
        var header = new Header { Left = new TextBlock("old") };
        using var app = new LayoutTestApp(new VStack(header));

        header.Left = null;
        app.Settle();

        Assert.DoesNotContain("old", app.Screen);
    }

    [TestMethod]
    public void ComputedProperty_SetWhileRunning_IsShown()
    {
        var text = new TextBlock("old");
        using var app = new LayoutTestApp(new VStack(text));

        text.Text(() => "a longer text");
        app.Settle();

        Assert.AreEqual("a longer text", app.Row(0));
    }

    [TestMethod]
    public void DynamicUpdate_RegisteredWhileRunning_IsApplied()
    {
        var text = new TextBlock("old");
        using var app = new LayoutTestApp(new VStack(text));

        text.Update(static block => block.Text = "a longer text");
        app.Settle();

        Assert.AreEqual("a longer text", app.Row(0));
    }
}
