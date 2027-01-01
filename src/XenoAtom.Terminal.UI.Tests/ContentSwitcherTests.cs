// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Animation;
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
        var switcher = new ContentSwitcher(new Button("page 0"), new Border(button));
        Visual? source = null;
        switcher.KeyDownRouted += (_, e) => source = e.OriginalSource;

        using var driver = new TerminalAppTestDriver(switcher);
        driver.Tick();
        switcher.SelectedIndex = 1;
        driver.Tick();
        Assert.AreSame(button, driver.App.FocusedElement);

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Unknown, Char = TerminalChar.CtrlQ, Modifiers = TerminalModifiers.Ctrl });
        driver.Tick();

        Assert.AreSame(button, source);
        Assert.IsTrue(driver.App.IsStopRequested);
    }

    [TestMethod]
    public void Only_The_Selected_Page_Is_Attached_Even_After_Reattaching_The_Switcher()
    {
        var first = new TextBlock("page 0");
        var nested = new TextBlock("nested");
        var second = new Border(nested);
        var switcher = new ContentSwitcher(first, second);
        var root = new VStack(switcher);

        using (var driver = new TerminalAppTestDriver(root))
        {
            driver.Tick();
            Assert.AreSame(driver.App, first.App);
            Assert.IsNull(second.App);
            Assert.IsNull(nested.App);
            TestThreads.Run(() => nested.Text = "changed");

            switcher.SelectedIndex = 1;
            Assert.IsNull(first.App);
            Assert.AreSame(driver.App, nested.App);
            driver.Tick();
            Assert.AreEqual("changed", nested.Text);
            root.Children.Remove(switcher);
            Assert.IsNull(nested.App);

            root.Children.Add(switcher);
            driver.Tick();
            Assert.IsNull(first.App);
            Assert.AreSame(driver.App, nested.App);
        }

        Assert.IsNull(first.App);
        Assert.IsNull(second.App);
        Assert.IsNull(nested.App);
    }

    [TestMethod]
    public void Hidden_Spinner_Does_Not_Advance_Before_Or_After_Selection()
    {
        var spinner = new Spinner();
        var animation = (IAnimatedVisual)spinner;
        var switcher = new ContentSwitcher(new TextBlock("home"), new Border(spinner));
        using var driver = new TerminalAppTestDriver(switcher);
        var initial = animation.NextAnimationTick;
        driver.Tick(100);
        Assert.AreEqual(initial, animation.NextAnimationTick);

        switcher.SelectedIndex = 1;
        driver.Tick(100);
        var visible = animation.NextAnimationTick;
        Assert.AreNotEqual(initial, visible);

        switcher.SelectedIndex = 0;
        driver.Tick(2);
        var frame = driver.App.FrameIndex;
        driver.Tick(100);
        Assert.AreEqual(visible, animation.NextAnimationTick);
        Assert.AreEqual(frame, driver.App.FrameIndex);

        switcher.SelectedIndex = 1;
        driver.Tick(100);
        Assert.AreNotEqual(visible, animation.NextAnimationTick);
    }

    [TestMethod]
    public void Changing_The_Page_Collection_Updates_The_Attachment()
    {
        var first = new Button("first");
        var second = new Button("second");
        var switcher = new ContentSwitcher(first);
        using var driver = new TerminalAppTestDriver(switcher);
        driver.Tick();
        switcher.Children.Add(second);
        Assert.IsNull(second.App);
        switcher.Children.Move(1, 0);
        Assert.AreSame(driver.App, second.App);
        Assert.IsNull(first.App);
        Assert.AreSame(second, driver.App.FocusedElement);
        switcher.Children.RemoveAt(0);
        Assert.IsNull(second.App);
        Assert.AreSame(driver.App, first.App);
        switcher.Children[0] = second;
        Assert.IsNull(first.App);
        Assert.AreSame(driver.App, second.App);
        switcher.Children.Clear();
        Assert.IsNull(second.App);
        switcher.Children.Add(second);
        Assert.AreSame(driver.App, second.App);
    }

    [TestMethod]
    public void A_Bound_Index_Routes_Text_To_The_Selected_Page_After_Returning()
    {
        var index = new State<int>(0);
        var editor = new TextBox();
        var switcher = new ContentSwitcher(new Button("first"), editor).SelectedIndex(index);
        using var app = new LayoutTestApp(switcher);

        index.Value = 1;
        app.Driver.Backend.PushEvent(new TerminalTextEvent { Text = "abc" });
        app.Settle();
        Assert.AreEqual("abc", editor.Text);
        index.Value = 0;
        app.Settle();
        Assert.IsNull(editor.App);

        index.Value = 1;
        app.Driver.Backend.PushEvent(new TerminalTextEvent { Text = "d" });
        app.Settle();
        Assert.AreEqual("abcd", editor.Text);
        StringAssert.Contains(app.Row(0), "abcd");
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

        switcher.SelectedIndex = 0;
        app.Settle();
        text.Value = "while hidden";
        switcher.SelectedIndex = 1;
        app.Settle();
        Assert.AreEqual("while hidden", app.Row(0));
    }

    [TestMethod]
    public void Selecting_A_Page_Read_By_Another_App_Is_Refused_Before_Anything_Changes()
    {
        var shared = new TextBlock("shared");
        var page = new Button("page 0");
        var other = new Border(shared);
        var switcher = new ContentSwitcher(page, other);
        using var app = new LayoutTestApp(new TextBlock(() => shared.Text!));

        TestThreads.Run(() =>
        {
            using var next = new LayoutTestApp(switcher);
            Assert.Throws<InvalidOperationException>(() => switcher.SelectedIndex = 1);
            Assert.AreEqual(0, switcher.SelectedIndex);
            Assert.AreSame(next.App, page.App);
            Assert.AreSame(page, next.App.FocusedElement);
            Assert.IsNull(other.App);

            Assert.Throws<InvalidOperationException>(() => switcher.Children.Move(1, 0));
            Assert.Throws<InvalidOperationException>(() => switcher.Children.Move(0, 1));
            Assert.Throws<InvalidOperationException>(() => switcher.Children.RemoveAt(0));
            Assert.Throws<InvalidOperationException>(() => switcher.Children.RemoveRange(0, 1));
            Assert.AreSame(page, switcher.Children[0]);

            // Inserting before the active page can shift the unavailable page into its slot.
            switcher.Children.Add(new Button("last"));
            switcher.SelectedIndex = 2;
            var extra = new Button("extra");
            Assert.Throws<InvalidOperationException>(() => switcher.Children.Insert(0, extra));
            Assert.IsNull(extra.Parent);
            Assert.AreSame(next.App, switcher.Children[2].App);
            Assert.IsNull(other.App);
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
