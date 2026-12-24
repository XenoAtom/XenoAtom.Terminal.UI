// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;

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

    [TestMethod]
    [DataRow(Phase.PrepareChildren)]
    [DataRow(Phase.Measure)]
    [DataRow(Phase.Arrange)]
    [DataRow(Phase.AfterArrange)]
    public void ReplacingASlotOfAVisualThatWasLaidOutBefore_ShowsTheNewVisual(Phase phase)
    {
        var header = new Header { Left = new TextBlock("old") };
        var later = new ActingVisual(phase, () => header.Left = new TextBlock("a longer text"));
        using var app = new LayoutTestApp(new VStack(header, later));

        later.Enabled = true;
        app.Settle();

        Assert.AreEqual("a longer text", app.Row(0));
    }

    [TestMethod]
    [DataRow(Phase.PrepareChildren)]
    [DataRow(Phase.Measure)]
    [DataRow(Phase.Arrange)]
    [DataRow(Phase.AfterArrange)]
    public void ReplacingASlotBehindAPopup_ShowsTheNewVisual(Phase phase)
    {
        var header = new Header { Left = new TextBlock("old") };
        var later = new ActingVisual(phase, () => header.Left = new TextBlock("a longer text"));
        using var app = new LayoutTestApp(new VStack(header, later));
        new Popup(new Button("modal")) { OffsetY = 5 }.Show();
        app.Settle();

        later.Enabled = true;
        app.Settle();

        Assert.AreEqual("a longer text", app.Row(0));
    }

    [TestMethod]
    [DataRow(Phase.PrepareChildren)]
    [DataRow(Phase.Measure)]
    [DataRow(Phase.Arrange)]
    [DataRow(Phase.AfterArrange)]
    public void RegisteringAnUpdateOfAVisualThatWasLaidOutBefore_LaysItOutAgain(Phase phase)
    {
        var earlier = new PlainModelVisual();
        var later = new ActingVisual(phase, () => earlier.Update(static visual => visual.Rows = 3));
        using var app = new LayoutTestApp(new VStack(earlier, later));

        later.Enabled = true;
        app.Settle();

        Assert.AreEqual(3, earlier.Bounds.Height);
        Assert.AreEqual(3, later.Bounds.Y);
    }

    [TestMethod]
    [DataRow(Phase.PrepareChildren)]
    [DataRow(Phase.Measure)]
    [DataRow(Phase.Arrange)]
    [DataRow(Phase.AfterArrange)]
    public void AddingAChildToAnAncestor_ShowsTheNewVisual(Phase phase)
    {
        // The header measures its left slot before its right one.
        var header = new Header();
        var child = new ActingVisual(phase, () => header.Left = new TextBlock("added"));
        header.Right = child;
        using var app = new LayoutTestApp(new VStack(header));

        child.Enabled = true;
        app.Settle();

        Assert.StartsWith("added", app.Row(0));
    }

    [TestMethod]
    [DataRow(nameof(Header), Phase.Measure)]
    [DataRow(nameof(Footer), Phase.Measure)]
    [DataRow(nameof(StatusBar), Phase.Measure)]
    [DataRow(nameof(Header), Phase.Arrange)]
    [DataRow(nameof(Footer), Phase.Arrange)]
    [DataRow(nameof(StatusBar), Phase.Arrange)]
    public void ReplacingASlotWhileAnEarlierOneIsLaidOut_LeavesTheOldVisualAlone(string control, Phase phase)
    {
        var old = new PlainModelVisual();
        Visual bar;
        switch (control)
        {
            case nameof(Header):
                var header = new Header { Right = old };
                header.Left = new ActingVisual(phase, () => header.Right = new TextBlock("new")) { Enabled = true };
                bar = header;
                break;
            case nameof(Footer):
                var footer = new Footer { Right = old };
                footer.Left = new ActingVisual(phase, () => footer.Right = new TextBlock("new")) { Enabled = true };
                bar = footer;
                break;
            default:
                var status = new StatusBar { RightText = old };
                status.LeftText = new ActingVisual(phase, () => status.RightText = new TextBlock("new")) { Enabled = true };
                bar = status;
                break;
        }

        using var app = new LayoutTestApp(new VStack(bar));

        Assert.EndsWith("new", app.Row(0));
        Assert.AreEqual(phase == Phase.Measure ? 0 : 1, old.MeasureCount);
        Assert.AreEqual(0, old.ArrangeCount);
    }

    [TestMethod]
    public void ReplacingTheContentOfAPopupWhileItIsMeasured_ShowsTheNewVisual()
    {
        using var app = new LayoutTestApp(new TextBlock("base"));
        var popup = new Popup();
        popup.Content = new ActingVisual(Phase.Measure, () => popup.Content = new TextBlock("replacement")) { Enabled = true };

        popup.Show();
        app.Settle();

        Assert.Contains("replacement", app.Screen);
    }

    [TestMethod]
    [DataRow(Phase.Measure)]
    [DataRow(Phase.Arrange)]
    public void RegisteringAnUpdateOfTheRunningVisual_LaysItOutAgain(Phase phase)
    {
        var visual = new SelfUpdatingVisual(phase);
        using var app = new LayoutTestApp(new VStack(visual));

        Assert.AreEqual(3, visual.Bounds.Height);
    }

    [TestMethod]
    public void AVisualThatReplacesItsOwnChildInArrange_NeedsOnePass()
    {
        var control = new RealizingVisual();
        using var app = new LayoutTestApp(new VStack(control));

        control.Text = "changed";
        app.Settle();

        Assert.AreEqual("changed", app.Row(0));
        Assert.AreEqual(1, app.App.LastLayoutPassCount);
    }

    /// <summary>When an <see cref="ActingVisual"/> runs its action.</summary>
    public enum Phase
    {
        PrepareChildren,
        Measure,
        Arrange,
        AfterArrange,
    }
}

/// <summary>
/// Runs an action once, in one of its phases.
/// </summary>
internal sealed class ActingVisual(LayoutInvalidationTests.Phase phase, Action action) : Visual
{
    private readonly State<bool> _enabled = new(false);
    private bool _done;

    public bool Enabled
    {
        get => _enabled.Value;
        set => _enabled.Value = value;
    }

    protected override void PrepareChildren() => Act(LayoutInvalidationTests.Phase.PrepareChildren);

    protected override SizeHints MeasureCore(in LayoutConstraints constraints)
    {
        Act(LayoutInvalidationTests.Phase.Measure);
        return SizeHints.Fixed(new Size(3, 1));
    }

    protected override void ArrangeCore(in Rectangle finalRect)
    {
        Act(LayoutInvalidationTests.Phase.Arrange);
        if (Enabled)
        {
            BindingManager.Current.RunAfterTracking(() => Act(LayoutInvalidationTests.Phase.AfterArrange));
        }
    }

    private void Act(LayoutInvalidationTests.Phase current)
    {
        if (current == phase && Enabled && !_done)
        {
            _done = true;
            action();
        }
    }
}

/// <summary>
/// Has a height that no binding tells about.
/// </summary>
internal sealed class PlainModelVisual : Visual
{
    public int Rows { get; set; } = 1;

    public int MeasureCount { get; private set; }

    public int ArrangeCount { get; private set; }

    protected override SizeHints MeasureCore(in LayoutConstraints constraints)
    {
        MeasureCount++;
        return SizeHints.Fixed(new Size(3, Rows));
    }

    protected override void ArrangeCore(in Rectangle finalRect) => ArrangeCount++;
}

/// <summary>
/// Registers an update of itself in one of its phases, which changes its height.
/// </summary>
internal sealed class SelfUpdatingVisual(LayoutInvalidationTests.Phase phase) : Visual
{
    private int _rows = 1;
    private bool _done;

    protected override SizeHints MeasureCore(in LayoutConstraints constraints)
    {
        Register(LayoutInvalidationTests.Phase.Measure);
        return SizeHints.Fixed(new Size(3, _rows));
    }

    protected override void ArrangeCore(in Rectangle finalRect) => Register(LayoutInvalidationTests.Phase.Arrange);

    private void Register(LayoutInvalidationTests.Phase current)
    {
        if (current == phase && !_done)
        {
            _done = true;
            RegisterDynamicUpdate(_ => _rows = 3);
        }
    }
}

/// <summary>
/// Creates its child while it is arranged, as a control does that realizes the visible items only.
/// </summary>
internal sealed class RealizingVisual : Visual
{
    private readonly State<string> _text = new("");
    private Visual? _child;

    public string Text
    {
        get => _text.Value;
        set => _text.Value = value;
    }

    protected override int ChildrenCount => _child is null ? 0 : 1;

    protected override Visual GetChild(int index) => _child!;

    protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(new Size(20, 1));

    protected override void ArrangeCore(in Rectangle finalRect)
    {
        if (_child is not null)
        {
            DetachChild(_child);
        }

        _child = new TextBlock(Text);
        AttachChild(_child);
        _child.Measure(new LayoutConstraints(0, finalRect.Width, 0, finalRect.Height));
        _child.Arrange(finalRect);
    }
}
