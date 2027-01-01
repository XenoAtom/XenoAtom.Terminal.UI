// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class ContentSwitcherTests
{
    [TestMethod]
    public void Focus_Follows_The_First_Switch_Between_Button_Pages_And_Back()
    {
        var first = new Button("first");
        var second = new Button("second");
        var switcher = new ContentSwitcher(first, second);

        using var driver = new TerminalAppTestDriver(switcher);
        driver.Tick();
        Assert.AreSame(first, driver.App.FocusedElement);

        switcher.SelectedIndex = 1;
        driver.Tick();
        Assert.AreSame(second, driver.App.FocusedElement);

        switcher.SelectedIndex = 0;
        driver.Tick();
        Assert.AreSame(first, driver.App.FocusedElement);
    }

    [TestMethod]
    public void Nested_Focus_Moves_Only_When_The_Active_Page_Changes()
    {
        var current = new Button("current").AutoFocus(true);
        var next = new Button("next");
        var index = new State<int>(0);
        var switcher = new ContentSwitcher(new VStack(new Button("other"), current), new Border(next))
            .SelectedIndex(() => index.Value);

        using var driver = new TerminalAppTestDriver(switcher);
        driver.Tick();
        Assert.AreSame(current, driver.App.FocusedElement);

        index.Value = -1; // Still the first page after clamping.
        driver.Tick();
        Assert.AreSame(current, driver.App.FocusedElement);

        index.Value = 1;
        driver.Tick();
        Assert.AreSame(next, driver.App.FocusedElement);
    }

    [TestMethod]
    public void Switching_Pages_Preserves_Focus_Outside_The_Switcher()
    {
        var outside = new Button("outside");
        var switcher = new ContentSwitcher(new Button("first"), new Button("second"));

        using var driver = new TerminalAppTestDriver(new VStack(outside, switcher));
        driver.Tick();
        Assert.AreSame(outside, driver.App.FocusedElement);

        switcher.SelectedIndex = 1;
        driver.Tick();
        Assert.AreSame(outside, driver.App.FocusedElement);
    }

    [TestMethod]
    public void Measures_And_Arranges_Only_Selected_Child()
    {
        var first = new CountingVisual(new Size(3, 1));
        var second = new CountingVisual(new Size(7, 2));

        var switcher = new ContentSwitcher();
        switcher.Children.Add(first);
        switcher.Children.Add(second);
        switcher.SelectedIndex = 1;

        switcher.Measure(new Size(100, 100));
        Assert.AreEqual(new Size(7, 2), switcher.DesiredSize);
        Assert.AreEqual(0, first.MeasureCount);
        Assert.AreEqual(1, second.MeasureCount);

        switcher.Arrange(new Rectangle(0, 0, 10, 10));
        Assert.AreEqual(0, first.ArrangeCount);
        Assert.AreEqual(1, second.ArrangeCount);
        Assert.AreEqual(new Rectangle(0, 0, 7, 2), second.Bounds);
    }

    [TestMethod]
    public void Exit_Gesture_Stops_The_App_When_A_Page_Selected_Later_Has_The_Focus()
    {
        var button = new Button("page 1");
        var switcher = new ContentSwitcher(new TextBlock("page 0"), button);

        using var driver = new TerminalAppTestDriver(switcher);
        driver.Tick();
        switcher.SelectedIndex = 1;
        driver.App.Focus(button);
        driver.Tick();
        Assert.AreSame(button, driver.App.FocusedElement);

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Unknown, Char = TerminalChar.CtrlQ, Modifiers = TerminalModifiers.Ctrl });
        driver.Tick();

        Assert.IsTrue(driver.App.IsStopRequested);
    }

    [TestMethod]
    public void Pages_Enter_And_Leave_The_App_With_The_Switcher()
    {
        var nested = new TextBlock("nested");
        var pages = new Visual[] { new TextBlock("page 0"), new Border(nested), new TextBlock("page 2") };
        var switcher = new ContentSwitcher(pages);
        var root = new VStack(switcher);

        using (var driver = new TerminalAppTestDriver(root))
        {
            driver.Tick();
            AssertApp(driver.App);

            // Every page that was shown leaves as well, not only the current one.
            switcher.SelectedIndex = 1;
            driver.Tick();
            root.Children.Remove(switcher);
            AssertApp(null);

            root.Children.Add(switcher);
            driver.Tick();
            AssertApp(driver.App);
        }

        AssertApp(null);

        void AssertApp(TerminalApp? expected)
        {
            foreach (var visual in (Visual[])[.. pages, nested])
            {
                Assert.AreSame(expected, visual.App);
            }
        }
    }

    [TestMethod]
    public void Page_Selected_Later_Shows_The_Changes_Of_A_Bound_Value()
    {
        var text = new State<string>("before");
        var switcher = new ContentSwitcher(new TextBlock("page 0"), new TextBlock(() => text.Value));

        using var app = new LayoutTestApp(switcher);
        switcher.SelectedIndex = 1;
        app.Settle();
        Assert.AreEqual("before", app.Row(0));

        text.Value = "after";
        app.Settle();
        Assert.AreEqual("after", app.Row(0));
    }

    [TestMethod]
    public void Switcher_With_A_Hidden_Page_Read_By_Another_App_Is_Refused_Before_Anything_Changes()
    {
        var shared = new TextBlock("shared");
        var page = new TextBlock("page 0");
        var switcher = new ContentSwitcher(page, shared);
        using var app = new LayoutTestApp(new TextBlock(() => shared.Text!));

        TestThreads.Run(() =>
        {
            var host = new VStack();
            using var next = new LayoutTestApp(host);

            Assert.Throws<InvalidOperationException>(() => host.Children.Add(switcher));

            Assert.IsEmpty(host.Children);
            Assert.IsNull(switcher.Parent);
            Assert.IsNull(switcher.App);
            Assert.IsNull(page.App);
        });
    }

    private sealed class CountingVisual : Visual
    {
        private readonly Size _desired;

        public CountingVisual(Size desired)
        {
            _desired = desired;
        }

        public int MeasureCount { get; private set; }

        public int ArrangeCount { get; private set; }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            MeasureCount++;
            return SizeHints.Fixed(constraints.Clamp(_desired));
        }

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            ArrangeCount++;
        }
    }
}
