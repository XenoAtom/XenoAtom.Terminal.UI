// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests that a run depends on the elements that existed before it, attached or not, and never on what it creates.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class UnattachedElementTests
{
    [TestMethod]
    public void TextBelowAScrollViewer_FollowsAControlInIt()
    {
        // The viewer attaches its content when it prepares its children, after the text was measured.
        var toggle = new Switch();
        var status = new TextBlock(() => $"on={toggle.IsOn}");
        using var app = new LayoutTestApp(new DockLayout().Bottom(status).Content(new ScrollViewer(new VStack(toggle))));
        Assert.AreEqual("on=False", app.Row(9));

        toggle.IsOn = true;
        app.Settle();

        Assert.AreEqual("on=True", app.Row(9));
    }

    [TestMethod]
    public void Text_FollowsAControlOnATabPageSelectedLater()
    {
        var toggle = new Switch();
        var tabs = new TabControl(new TabPage("one", new TextBlock("first")), new TabPage("two", new VStack(toggle)));
        using var app = new LayoutTestApp(new DockLayout().Top(new TextBlock(() => $"on={toggle.IsOn}")).Content(tabs));

        tabs.SelectedIndex = 1;
        app.Settle();
        toggle.IsOn = true;
        app.Settle();

        Assert.AreEqual("on=True", app.Row(0));
    }

    [TestMethod]
    public void Text_FollowsAControlThatIsNotInTheTree()
    {
        var toggle = new Switch();
        var host = new VStack();
        using var app = new LayoutTestApp(new DockLayout().Top(new TextBlock(() => $"on={toggle.IsOn}")).Content(host));

        toggle.IsOn = true;
        app.Settle();
        Assert.AreEqual("on=True", app.Row(0));

        host.Children.Add(toggle);
        app.Settle();
        toggle.IsOn = false;
        app.Settle();
        Assert.AreEqual("on=False", app.Row(0));

        host.Children.Remove(toggle);
        app.Settle();
        toggle.IsOn = true;
        app.Settle();
        Assert.AreEqual("on=True", app.Row(0));
    }

    [TestMethod]
    public void Text_FollowsAControlRemovedFromTheTree()
    {
        var toggle = new Switch();
        var host = new VStack(toggle);
        using var app = new LayoutTestApp(new VStack(host, new TextBlock(() => $"on={toggle.IsOn}")));

        host.Children.Remove(toggle);
        app.Settle();
        toggle.IsOn = true;
        app.Settle();

        Assert.AreEqual("on=True", app.Row(0));
    }

    [TestMethod]
    public void Text_FollowsANodeRemovedFromItsTree()
    {
        var node = new TreeNode("node");
        node.Children.Add(new TreeNode("child"));
        var tree = new TreeView();
        tree.Roots.Add(node);
        using var app = new LayoutTestApp(new DockLayout().Content(tree).Bottom(new TextBlock(() => $"expanded={node.IsExpanded}")));

        tree.Roots.Remove(node);
        app.Settle();
        node.IsExpanded = !node.IsExpanded;
        app.Settle();

        Assert.AreEqual($"expanded={node.IsExpanded}", app.Row(9));
    }

    [TestMethod]
    [DynamicData(nameof(Elements))]
    public void Text_FollowsEveryKindOfElement(string name, Func<object?> read, Action change)
    {
        using var app = new LayoutTestApp(new TextBlock(() => $"{name}={read()}"));
        var before = app.Row(0);

        change();
        app.Settle();

        Assert.AreEqual($"{name}={read()}", app.Row(0));
        Assert.AreNotEqual(before, app.Row(0));
    }

    public static IEnumerable<object[]> Elements
    {
        get
        {
            var task = new ProgressTask("work");
            yield return Element("progress task", () => task.Value, () => task.Value = 5);
            var bar = new BarChartItem("bar", 1);
            yield return Element("bar", () => bar.Value, () => bar.Value = 5);
            var segment = new BreakdownSegment(1, "segment");
            yield return Element("segment", () => segment.Value, () => segment.Value = 5);
            var node = new TreeNode("node");
            yield return Element("node", () => node.IsExpanded, () => node.IsExpanded = !node.IsExpanded);
            var right = new TreeNodeRightVisual(new TextBlock("x"));
            yield return Element("right visual", () => right.Visibility, () => right.Visibility = TreeNodeRightVisualVisibility.Hover);
            var menuItem = new MenuItem("item");
            yield return Element("menu item", () => menuItem.IsEnabled, () => menuItem.IsEnabled = false);
            var page = new TabPage("page", "content");
            yield return Element("page", () => page.IsEnabled, () => page.IsEnabled = false);
            var column = new DataGridColumn<int> { Key = "key" };
            yield return Element("column", () => column.Visible, () => column.Visible = false);
            var scrolled = new TextArea();
            yield return Element("scroll model", () => scrolled.Scroll.Version, () => scrolled.Scroll.SetExtent(5, 5));
            var userElement = new UserElement();
            yield return Element("user element", () => userElement.Value, () => userElement.Value = "changed");
            var list = new VStack();
            yield return Element("list", () => list.Children.Count, () => list.Children.Add(new TextBlock("child")));

            static object[] Element(string name, Func<object?> read, Action change) => [name, read, change];
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Factory_DoesNotDependOnWhatItCreates(bool inContainer)
    {
        var builds = 0;
        Switch? created = null;
        using var app = new LayoutTestApp(new VStack(new ComputedVisual(() =>
        {
            builds++;
            created = new Switch();
            var label = created.IsOn ? "built on" : "built off";
            return inContainer ? new VStack(created, new TextBlock(label)) : created;
        })));

        created!.IsOn = true;
        app.Settle();

        Assert.AreEqual(1, builds);
    }

    [TestMethod]
    public void Factory_DoesNotDependOnAnExistingControlThatItPlacesInWhatItCreates()
    {
        // Built again, it would add the control to a second parent.
        var builds = 0;
        var existing = new Switch();
        using var app = new LayoutTestApp(new VStack(new ComputedVisual(() =>
        {
            builds++;
            if (!existing.IsOn)
            {
                existing.IsOn = true;
            }

            return new VStack(existing, new TextBlock("label"));
        })));

        existing.IsOn = false;
        app.Settle();

        Assert.AreEqual(1, builds);
        Assert.IsNotNull(existing.App);
    }

    [TestMethod]
    public void Factory_DependsOnAnExistingControlThatItReturns()
    {
        var existing = new Switch();
        var other = new TextBlock("other");
        using var app = new LayoutTestApp(new VStack(new ComputedVisual(() => existing.IsOn ? other : existing)));

        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual("other", app.Row(0));
    }

    [TestMethod]
    public void Factory_DoesNotDependOnACopiedPage()
    {
        var template = new TabPage("header", "content");
        using var session = BindingManager.Current.StartTracking();

        var copy = template with { };
        _ = copy.IsEnabled;
        _ = template.IsEnabled;

        Assert.IsFalse(session.Reads.Any(read => ReferenceEquals(read.Owner, copy)));
        Assert.IsTrue(session.Reads.Any(read => ReferenceEquals(read.Owner, template)));
    }

    [TestMethod]
    public void TabPages_CompareByValue()
    {
        var header = new TextBlock("header");
        var content = new TextBlock("content");
        var page = new TabPage(header, content) { IsEnabled = false, ShowCloseButton = true, Data = 1 };

        Assert.AreEqual(new TabPage(header, content), new TabPage(header, content));
        Assert.AreEqual(new TabPage(header, content).GetHashCode(), new TabPage(header, content).GetHashCode());
        Assert.AreNotEqual(new TabPage(header, content), page);
    }

    [TestMethod]
    public void CopiedTabPage_HasEveryValueOfTheOriginal()
    {
        var closed = 0;
        var page = new TabPage("header", "content") { IsEnabled = false, ShowCloseButton = true, Data = 1 };
        page.RequestClosing += (_, _) => closed++;
        page.Closed += (_, _) => closed++;

        var copy = page with { };

        // Record equality compares every field, so that a field forgotten by the copy fails here.
        Assert.AreEqual(page, copy);
        Assert.AreNotSame(page, copy);
        Assert.AreEqual(2, (page with { Data = 2 }).Data);
        copy.RaiseRequestClosing(new TabControl(), 0, TabCloseReason.Programmatic);
        copy.RaiseClosed(new TabControl(), 0, TabCloseReason.Programmatic);
        Assert.AreEqual(2, closed);
    }

    [TestMethod]
    public void AnElementChangedByTheRunThatHasReadIt_RepeatsTheRun()
    {
        var text = new TextBlock("ab");
        var visual = new MeasureAction(() =>
        {
            var length = text.Text!.Length;
            text.Text = "changed";
            return new Size(length, 1);
        });
        using var app = new LayoutTestApp(new VStack(visual) { HorizontalAlignment = Align.Start });

        Assert.AreEqual(7, visual.DesiredSize.Width);
    }

    [TestMethod]
    public void AnElementAttachedAndChangedByANestedRun_RepeatsTheRunThatHasReadIt()
    {
        var text = new TextBlock("ab");
        var container = new ReadingContainer(new AttachingVisual(text, () => text.Text = "changed"), () => text.Text!.Length);
        using var app = new LayoutTestApp(new VStack(container) { HorizontalAlignment = Align.Start });

        Assert.AreEqual(7, container.DesiredSize.Width);
    }

    [TestMethod]
    public void BoundValue_FollowsAnUnattachedSource()
    {
        var source = new TextBlock("before");
        var target = new TextBlock(((TextBlock.IBindings)source).Text);
        using var app = new LayoutTestApp(target);

        source.Text = "after";
        app.Settle();

        Assert.AreEqual("after", app.Row(0));
    }

    [TestMethod]
    public void BoundValue_FollowsAWriteThatIsNotNotified()
    {
        var state = new State<string?>("before");
        var element = new UserElement();
        var boundToState = new TextBlock(state);
        var boundToElement = new TextBlock(element.Binding);

        using (BindingManager.Current.SuppressWriteTracking())
        {
            state.Value = "after";
            element.Value = "after";
        }

        Assert.AreEqual("after", boundToState.Text);
        Assert.AreEqual("after", boundToElement.Text);
    }

    [TestMethod]
    public void UnattachedControl_ReadByAnApp_BelongsToItsThread()
    {
        var control = new TextBlock("before");
        var unread = new TextBlock("before");
        using (var app = new LayoutTestApp(new TextBlock(() => control.Text!)))
        {
            TestThreads.Run(() =>
            {
                unread.Text = "after";
                Assert.Throws<InvalidOperationException>(() => control.Text = "after");
            });

            Assert.AreEqual("before", control.Text);
        }

        TestThreads.Run(() => control.Text = "after");
        Assert.AreEqual("after", control.Text);
    }

    /// <summary>An element that shares no base class with the library.</summary>
    private sealed class UserElement : IVisualElement
    {
        private static readonly BindingAccessor<string?> Accessor = new(
            "Value",
            static element => ((UserElement)element).Value,
            static (element, value) => ((UserElement)element).Value = value);

        private string? _value = "initial";

        public TerminalApp? App => null;

        public Binding<string?> Binding => new(this, Accessor);

        public string? Value
        {
            get => BindingManager.Current.GetValue(this, ref _value, Accessor);
            set => BindingManager.Current.SetValue(this, ref _value, value, Accessor);
        }
    }

    /// <summary>Takes its width from a value that it reads before it measures its child.</summary>
    private sealed class ReadingContainer : Visual
    {
        private readonly Visual _child;
        private readonly Func<int> _readWidth;

        public ReadingContainer(Visual child, Func<int> readWidth)
        {
            _child = child;
            _readWidth = readWidth;
            AttachChild(child);
        }

        protected override int ChildrenCount => 1;

        protected override Visual GetChild(int index) => _child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var width = _readWidth();
            _child.Measure(constraints);
            return SizeHints.Fixed(new Size(width, 2));
        }
    }

    /// <summary>Attaches a child while it is measured, then sets it up.</summary>
    private sealed class AttachingVisual(Visual child, Action setUp) : Visual
    {
        protected override int ChildrenCount => child.Parent is null ? 0 : 1;

        protected override Visual GetChild(int index) => child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            if (child.Parent is null)
            {
                AttachChild(child);
            }

            setUp();
            return child.Measure(constraints);
        }
    }

    private sealed class MeasureAction(Func<Size> measure) : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(measure());
    }
}
