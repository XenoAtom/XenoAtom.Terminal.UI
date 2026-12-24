// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Reflection;
using System.Runtime.CompilerServices;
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
    [DynamicData(nameof(Placements))]
    public void Factory_DoesNotDependOnAnExistingControlThatItPlacesInWhatItCreates(string name, Func<Switch, Visual> place)
    {
        // Built again, it would add the control to a second parent, or at least lose the state of what it has created.
        var builds = 0;
        var existing = new Switch();
        using var app = new LayoutTestApp(new VStack(new ComputedVisual(() =>
        {
            builds++;
            if (!existing.IsOn)
            {
                existing.IsOn = true;
            }

            return place(existing);
        })));
        Assert.AreEqual(1, builds, name);

        existing.IsOn = false;
        app.Settle();

        Assert.AreEqual(1, builds, name);
    }

    public static IEnumerable<object[]> Placements
    {
        get
        {
            yield return Placement("in a stack", existing => new VStack(existing, new TextBlock("label")));
            yield return Placement("in a viewer, which attaches it later", existing => new ScrollViewer(existing));
            yield return Placement("on a page that is not selected", existing => new TabControl(new TabPage("one", "first"), new TabPage("two", existing)));
            yield return Placement("in a nested factory", existing => new VStack(new ComputedVisual(() => existing)));

            static object[] Placement(string name, Func<Switch, Visual> place) => [name, place];
        }
    }

    [TestMethod]
    public void Factory_DoesNotDependOnAnExistingControlInsideAnotherOneThatItPlaces()
    {
        var builds = 0;
        var existing = new Switch();
        var panel = new VStack(existing);
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            _ = existing.IsOn;
            return new ScrollViewer(panel);
        }));

        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual(1, builds);
    }

    [TestMethod]
    [DynamicData(nameof(Removals))]
    public void Factory_DependsOnAnExistingControlThatItTakesOutAgain(string name, Func<Switch, Visual, Visual> place)
    {
        var existing = new Switch();
        using var app = new LayoutTestApp(new ComputedVisual(() => place(existing, new TextBlock(existing.IsOn ? "on" : "off"))));

        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual("on", app.Row(0), name);
    }

    public static IEnumerable<object[]> Removals
    {
        get
        {
            yield return Removal("content of a viewer", (existing, label) => new ScrollViewer(existing) { Content = label });
            yield return Removal("child removed", (existing, label) =>
            {
                var stack = new VStack(existing, label);
                stack.Children.Remove(existing);
                return stack;
            });
            yield return Removal("child replaced", (existing, label) =>
            {
                var stack = new VStack(existing);
                stack.Children[0] = label;
                return stack;
            });
            yield return Removal("children cleared", (existing, label) =>
            {
                var stack = new VStack(existing);
                stack.Children.Clear();
                stack.Children.Add(label);
                return stack;
            });

            static object[] Removal(string name, Func<Switch, Visual, Visual> place) => [name, place];
        }
    }

    [TestMethod]
    public void Factory_DependsOnAnExistingControlThatHasLeftWhatItCreated()
    {
        var builds = 0;
        var existing = new Switch();
        ScrollViewer? viewer = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            _ = existing.IsOn;
            return viewer = new ScrollViewer(existing);
        }));
        viewer!.Content = null;
        app.Settle();

        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual(2, builds);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Factory_DependsOnAnExistingControlThatHasMovedToAnotherParent(bool isContent)
    {
        var existing = new Switch();
        var other = new VStack();
        VStack? stack = null;
        ScrollViewer? viewer = null;
        var factory = new ComputedVisual(() =>
        {
            var label = new TextBlock(existing.IsOn ? "on" : "off");
            var isFirst = stack is null;
            stack = new VStack(label);
            viewer = new ScrollViewer();
            if (isFirst && isContent)
            {
                viewer.Content = existing;
            }
            else if (isFirst)
            {
                stack.Children.Add(existing);
            }

            return new VStack(stack, viewer);
        });
        using var app = new LayoutTestApp(new VStack(factory, other));
        stack!.Children.Remove(existing);
        viewer!.Content = null;
        app.Settle();
        other.Children.Add(existing);
        app.Settle();

        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual("on", app.Row(0));
    }

    [TestMethod]
    public void Factory_DependsOnAnExistingMenuItemThatHasLeftWhatItCreated()
    {
        var item = new MenuItem("item");
        MenuBar? bar = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            var isFirst = bar is null;
            var label = new TextBlock($"enabled={item.IsEnabled}");
            bar = new MenuBar();
            if (isFirst)
            {
                bar.Items.Add(item);
            }

            return new VStack(label, bar);
        }));
        bar!.Items.Remove(item);
        app.Settle();

        item.IsEnabled = false;
        app.Settle();

        Assert.AreEqual("enabled=False", app.Row(0));
    }

    [TestMethod]
    public void Factory_DependsOnAnExistingElementThatHasLeftWhatItCreated()
    {
        var bar = new BarChartItem("bar", 1);
        BarChart? chart = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            var isFirst = chart is null;
            var label = new TextBlock($"value={bar.Value}");
            chart = new BarChart();
            if (isFirst)
            {
                chart.Items.Add(bar);
            }

            return new VStack(label, chart);
        }));
        chart!.Items.Remove(bar);
        app.Settle();

        bar.Value = 7;
        app.Settle();

        Assert.AreEqual("value=7", app.Row(0));
    }

    [TestMethod]
    public void Factory_DoesNotDependOnAnExistingControlOnAPageThatIsNoLongerSelected()
    {
        var builds = 0;
        var existing = new Switch();
        TabControl? tabs = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            _ = existing.IsOn;
            return tabs = new TabControl(new TabPage("first", existing), new TabPage("second", "text"));
        }));
        tabs!.SelectedIndex = 1;
        app.Settle();

        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual(1, builds);
        Assert.AreEqual(1, tabs.SelectedIndex);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Factory_DependsOnAnExistingControlOnAPageThatIsClosed(bool wasSelected)
    {
        var existing = new Switch();
        TabControl? tabs = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            var isFirst = tabs is null;
            var label = new TextBlock(existing.IsOn ? "on" : "off");
            tabs = new TabControl(new TabPage("first", "text"));
            if (isFirst)
            {
                tabs.AddTab(new TabPage("second", existing));
            }

            return new VStack(label, tabs);
        }));
        if (wasSelected)
        {
            tabs!.SelectedIndex = 1;
            app.Settle();
            tabs.SelectedIndex = 0;
            app.Settle();
        }

        Assert.IsTrue(tabs!.TryCloseTab(1));
        app.Settle();
        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual("on", app.Row(0));
    }

    [TestMethod]
    public void Factory_DependsOnTheIconOfAMenuItemThatIsRemoved()
    {
        var existing = new Switch();
        MenuBar? bar = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            var isFirst = bar is null;
            var label = new TextBlock(existing.IsOn ? "on" : "off");
            bar = new MenuBar();
            if (isFirst)
            {
                bar.Items.Add(new MenuItem("item") { Icon = existing });
            }

            return new VStack(label, bar);
        }));
        bar!.Items.Clear();
        app.Settle();

        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual("on", app.Row(0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Factory_FollowsTheContentOfAPage_NotItsData(bool isContentReplaced)
    {
        var builds = 0;
        var existing = new Switch();
        TabPage? page = null;
        TabControl? tabs = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            _ = existing.IsOn;
            page = new TabPage("third", existing) { Data = existing };
            return tabs = new TabControl(new TabPage("first", "text"), new TabPage("second", "text"), page);
        }));
        tabs!.SelectedIndex = 1;
        if (isContentReplaced)
        {
            page!.Content = new TextBlock("replaced");
        }
        else
        {
            page!.Data = null;
        }

        app.Settle();
        existing.IsOn = true;
        app.Settle();

        Assert.AreEqual(isContentReplaced ? 2 : 1, builds);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Factory_FollowsAnExistingControl_WhenItsFormerContainerIsShownByAnotherApp(bool wasShown)
    {
        var existing = new Switch();
        VStack? stack = null;
        ScrollViewer? viewer = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            var label = new TextBlock(existing.IsOn ? "on" : "off");
            if (viewer is not null)
            {
                return label;
            }

            viewer = new ScrollViewer(existing);
            stack = new VStack(label);
            if (wasShown)
            {
                stack.Children.Add(viewer);
            }

            return stack;
        }));
        viewer!.Content = null;
        app.Settle();
        stack!.Children.Remove(viewer);
        app.Settle();

        using var isShown = new ManualResetEventSlim();
        using var isDone = new ManualResetEventSlim();
        var other = Task.Factory.StartNew(
            () =>
            {
                try
                {
                    using var otherApp = new LayoutTestApp(viewer);
                    isShown.Set();
                    isDone.Wait(TestThreads.Timeout);
                }
                finally
                {
                    isShown.Set();
                }
            },
            TaskCreationOptions.LongRunning);
        Assert.IsTrue(isShown.Wait(TestThreads.Timeout));
        try
        {
            existing.IsOn = true;
            app.Settle();
        }
        finally
        {
            isDone.Set();
            other.GetAwaiter().GetResult();
        }

        Assert.AreEqual("on", app.Row(0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Factory_FollowsAnElementThatContainsItself(bool isMenuItem)
    {
        // On a thread of its own, which the test does not wait for when it hangs.
        TestThreads.Run(() =>
        {
            var item = new MenuItem("item");
            var node = new TreeNode("node");
            item.Items.Add(item);
            node.Children.Add(node);
            using var app = new LayoutTestApp(new ComputedVisual(() => new TextBlock(isMenuItem ? $"{item.IsEnabled}" : $"{!node.IsExpanded}")));
            Assert.AreEqual("True", app.Row(0));

            item.IsEnabled = false;
            node.IsExpanded = true;
            app.Settle();

            Assert.AreEqual("False", app.Row(0));
        });
    }

    [TestMethod]
    public void Factory_DoesNotKeepWhatItHasThrownAway()
    {
        var existing = new Switch();
        WeakReference? page = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            page = CreatePage(existing);
            return new TextBlock(existing.IsOn ? "on" : "off");
        }));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(page!.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference CreatePage(Visual content) => new(new TabPage("page", content));
    }

    [TestMethod]
    [DynamicData(nameof(ElementPlacements))]
    public void Factory_DoesNotDependOnAnExistingElementThatItPlacesInWhatItCreates(string name, Func<object?> read, Func<Visual> place, Action change)
    {
        var builds = 0;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            _ = read();
            return place();
        }));

        change();
        app.Settle();

        Assert.AreEqual(1, builds, name);
    }

    public static IEnumerable<object[]> ElementPlacements
    {
        get
        {
            var bar = new BarChartItem("bar", 1);
            yield return Placement("bar", () => bar.Value, () => new BarChart { Items = { bar } }, () => bar.Value = 5);
            var task = new ProgressTask("work");
            yield return Placement("progress task", () => task.Value, () => new ProgressTaskGroup { Tasks = { task } }, () => task.Value = 5);
            var node = new TreeNode("node");
            yield return Placement("node", () => node.IsExpanded, () => new TreeView { Roots = { node } }, () => node.IsExpanded = !node.IsExpanded);
            var child = new TreeNode("child");
            var tree = new TreeView();
            yield return Placement(
                "node below a new one, in an existing tree",
                () => child.IsExpanded,
                () =>
                {
                    tree.Roots.Add(new TreeNode("parent") { Children = { child } });
                    return new TextBlock("text");
                },
                () => child.IsExpanded = !child.IsExpanded);
            var menuItem = new MenuItem("item");
            yield return Placement("menu item", () => menuItem.IsEnabled, () => new MenuBar { Items = { new MenuItem("menu") { Items = { menuItem } } } }, () => menuItem.IsEnabled = false);

            static object[] Placement(string name, Func<object?> read, Func<Visual> place, Action change) => [name, read, place, change];
        }
    }

    [TestMethod]
    public void Update_FollowsAnElementThatItAddsToAnExistingControl()
    {
        var chart = new BarChart();
        var bar = new BarChartItem("bar", 1);
        var label = new TextBlock();
        var added = false;
        label.Update(text =>
        {
            text.Text = $"value={bar.Value}";
            if (!added)
            {
                added = true;
                chart.Items.Add(bar);
                bar.Value = 7;
            }
        });
        using var app = new LayoutTestApp(new VStack(label, chart));
        Assert.AreEqual("value=7", label.Text);

        bar.Value = 9;
        app.Settle();

        Assert.AreEqual("value=9", label.Text);
    }

    [TestMethod]
    public void AnElementPlacedByANestedRun_IsStillFollowedByTheOuterOne()
    {
        // The nested run has created the stack around the text. The container has not, and can run again.
        var text = new TextBlock("ab");
        var container = new ReadingContainer(new AttachingVisual(() => new VStack(text), () => { }), () => text.Text!.Length);
        using var app = new LayoutTestApp(new VStack(container) { HorizontalAlignment = Align.Start });

        text.Text = "changed";
        app.Settle();

        Assert.AreEqual(7, container.DesiredSize.Width);
    }

    [TestMethod]
    public void AnElementCreatedAndAttachedByTheRun_IsFollowed()
    {
        // As a control does that creates a child once and mirrors one of its values.
        TextBlock? created = null;
        var label = new TextBlock();
        var host = new VStack();
        host.Update(_ =>
        {
            if (created is null)
            {
                created = new TextBlock("before");
                host.Children.Add(created);
            }

            label.Text = created.Text;
        });
        using var app = new LayoutTestApp(new VStack(label, host));

        created!.Text = "after";
        app.Settle();

        Assert.AreEqual("after", label.Text);
    }

    [TestMethod]
    public void AnElementReadAgainOnceItIsAttached_IsFollowed()
    {
        var text = new TextBlock("before");
        var label = new TextBlock();
        var host = new VStack();
        host.Update(_ =>
        {
            label.Text = text.Text;
            if (host.Children.Count == 0)
            {
                host.Children.Add(new VStack(text));
                label.Text = text.Text;
            }
        });
        using var app = new LayoutTestApp(new VStack(label, host));

        text.Text = "after";
        app.Settle();

        Assert.AreEqual("after", label.Text);
    }

    [TestMethod]
    public void AnElementBeingBuilt_RaisesNoNotification()
    {
        // A write of an element that no run has read must stay cheap, whatever has been read of others.
        var read = new TextBlock("read");
        using (BindingManager.Current.StartTracking())
        {
            _ = read.Text;
        }

        var notified = new List<object?>();
        void OnValueChanged(Binding binding) => notified.Add(binding.Owner);
        BindingManager.Current.ValueChanged += OnValueChanged;
        try
        {
            _ = new TextBlock("built") { Text = "changed" };
            read.Text = "changed";
        }
        finally
        {
            BindingManager.Current.ValueChanged -= OnValueChanged;
        }

        Assert.HasCount(1, notified);
        Assert.AreSame(read, notified[0]);
    }

    [TestMethod]
    public void Factory_ThatAlwaysChangesAnExistingControl_LeavesTheAppIdle()
    {
        var builds = 0;
        var existing = new Switch();
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            existing.IsOn = !existing.IsOn;
            return new TextBlock(existing.IsOn ? "on" : "off");
        }));

        var settled = builds;
        app.Driver.Tick(5);

        Assert.AreEqual(settled, builds);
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

        Assert.AreEqual(page, copy);
        Assert.AreNotSame(page, copy);
        Assert.AreEqual(2, (page with { Data = 2 }).Data);
        copy.RaiseRequestClosing(new TabControl(), 0, TabCloseReason.Programmatic);
        copy.RaiseClosed(new TabControl(), 0, TabCloseReason.Programmatic);
        Assert.AreEqual(2, closed);
    }

    [TestMethod]
    public void CopiedTabPage_KeepsTheBindingsOfTheOriginal()
    {
        var enabled = new State<bool>(true);
        var page = new TabPage("header", "content");
        page.BindHeader(new State<Visual>("bound header"));
        page.BindContent(new State<Visual>("bound content"));
        page.BindIsEnabled(enabled);
        page.BindShowCloseButton(new State<bool>(true));
        page.BindData(new State<object?>("data"));

        var copy = page with { };

        // The copy constructor is written by hand: a field that it forgets fails here.
        foreach (var field in typeof(TabPage).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            Assert.AreEqual(field.GetValue(page), field.GetValue(copy), field.Name);
        }

        Assert.AreEqual(page, copy);
        copy.IsEnabled = false;
        Assert.IsFalse(enabled.Value);
        enabled.Value = true;
        Assert.IsTrue(page.IsEnabled);
        Assert.IsTrue(copy.IsEnabled);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CopyOfAnAttachedTabPage_LeavesTheControlToTheOriginal(bool isHeader)
    {
        var source = new State<Visual>("before");
        var page = new TabPage("header", "content");
        if (isHeader)
        {
            page.BindHeader(source);
        }
        else
        {
            page.BindContent(source);
        }

        var tabs = new TabControl(page);
        using var app = new LayoutTestApp(tabs);
        var copy = page with { };
        Assert.AreEqual(page, copy);

        source.Value = "after";
        app.Settle();

        Assert.AreSame(source.Value, isHeader ? page.Header : page.Content);
        Assert.AreSame(source.Value, isHeader ? copy.Header : copy.Content);
        Assert.Contains("after", app.Screen);
        Assert.DoesNotContain("before", app.Screen);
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
        var container = new ReadingContainer(new AttachingVisual(() => text, () => text.Text = "changed"), () => text.Text!.Length);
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
    private sealed class AttachingVisual(Func<Visual> create, Action setUp) : Visual
    {
        private Visual? _child;

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index) => _child!;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            if (_child is null)
            {
                _child = create();
                AttachChild(_child);
            }

            setUp();
            return _child.Measure(constraints);
        }
    }

    private sealed class MeasureAction(Func<Size> measure) : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(measure());
    }
}
