// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests that a child that cannot be attached leaves the visual tree as it was.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class VisualChildReplacementTests
{
    [TestMethod]
    public void SettingAChildOfAnotherVisual_KeepsTheCurrentChild()
    {
        var current = new TextBlock("current");
        var dock = new DockLayout { Bottom = current };
        var owned = new TextBlock("owned");
        var owner = new Border(owned);

        var exception = Assert.Throws<InvalidOperationException>(() => dock.Bottom = owned);

        Assert.AreEqual("The visual already has a parent.", exception.Message);
        Assert.AreSame(current, dock.Bottom);
        Assert.AreSame(dock, current.Parent);
        Assert.AreSame(owner, owned.Parent);
        Assert.AreSame(owned, owner.Content);
    }

    [TestMethod]
    public void ClearingTheProperty_WorksAfterARefusedChild()
    {
        var current = new TextBlock("current");
        var dock = new DockLayout { Bottom = current };
        var owned = new TextBlock("owned");
        _ = new Border(owned);
        Assert.Throws<InvalidOperationException>(() => dock.Bottom = owned);

        dock.Bottom = null;

        Assert.IsNull(dock.Bottom);
        Assert.IsNull(current.Parent);
    }

    [TestMethod]
    public void SettingAChildHeldByAnotherPropertyOfTheSameVisual_KeepsBoth()
    {
        var top = new TextBlock("top");
        var bottom = new TextBlock("bottom");
        var dock = new DockLayout { Top = top, Bottom = bottom };

        Assert.Throws<InvalidOperationException>(() => dock.Bottom = top);

        Assert.AreSame(top, dock.Top);
        Assert.AreSame(bottom, dock.Bottom);
        Assert.AreSame(dock, bottom.Parent);
    }

    [TestMethod]
    public void SettingAnAncestorAsChild_IsRefused()
    {
        var inner = new Border();
        var middle = new Border(inner);
        var outer = new Border(middle);

        var exception = Assert.Throws<InvalidOperationException>(() => inner.Content = outer);

        Assert.AreEqual("A visual cannot be attached to itself or to one of its descendants.", exception.Message);
        Assert.IsNull(inner.Content);
        Assert.IsNull(outer.Parent);
    }

    [TestMethod]
    public void SettingAVisualAsItsOwnChild_IsRefused()
    {
        var current = new TextBlock("current");
        var border = new Border(current);

        Assert.Throws<InvalidOperationException>(() => border.Content = border);

        Assert.AreSame(current, border.Content);
        Assert.AreSame(border, current.Parent);
        Assert.IsNull(border.Parent);
    }

    [TestMethod]
    public void BoundChildOfAnotherVisual_KeepsTheCurrentChild()
    {
        var current = new TextBlock("current");
        var state = new State<Visual?>(current);
        var border = new Border((Binding<Visual?>)state);
        var owned = new TextBlock("owned");
        var owner = new Border(owned);

        Assert.Throws<InvalidOperationException>(() => state.Value = owned);

        Assert.AreSame(border, current.Parent);
        Assert.AreSame(owner, owned.Parent);

        state.Value = null;
        Assert.IsNull(current.Parent);
        Assert.IsNull(border.Content);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BoundChild_SetByTheUpdateThatHasReadIt_IsShown(bool isBoundToAVisual)
    {
        var header = new Header();
        var state = new State<Visual?>(null);
        var viewer = new ScrollViewer();
        header.BindLeft(isBoundToAVisual ? ((ScrollViewer.IBindings)viewer).Content : state);
        using var app = new LayoutTestApp(new VStack(header, new TextBlock("text").Update(_ => header.Left ??= new TextBlock("default"))));

        Assert.AreEqual("default", app.Row(0).Trim());
        Assert.AreSame(header.Left, isBoundToAVisual ? viewer.Content : state.Value);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ChildThatABoundValueRefuses_LeavesTheCurrentOne(bool isRefusedByItsThread)
    {
        var current = new TextBlock("current");
        var next = new TextBlock("next");
        var header = new Header { Left = current };
        var state = new State<Visual?>(null);
        state.BindValue(((Header.IBindings)header).Left);
        using var app = new LayoutTestApp(new TextBlock(() => ReferenceEquals(state.Value, current) ? "current" : "next"));

        if (isRefusedByItsThread)
        {
            TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => header.Left = next));
        }
        else
        {
            using var session = BindingManager.Current.StartTracking();
            _ = state.Value;
            Assert.Throws<InvalidOperationException>(() => header.Left = next);
        }

        Assert.AreSame(current, header.Left);
        Assert.AreSame(header, current.Parent);
        Assert.IsNull(next.Parent);

        header.Left = next;
        app.Settle();
        Assert.AreEqual("next", app.Row(0));
    }

    [TestMethod]
    public void ReplacingAListItemWithAChildOfAnotherVisual_KeepsTheCurrentItem()
    {
        var first = new TextBlock("first");
        var second = new TextBlock("second");
        var stack = new VStack(first, second);
        var owned = new TextBlock("owned");
        var owner = new Border(owned);

        Assert.Throws<InvalidOperationException>(() => stack.Children[0] = owned);

        Assert.AreSame(first, stack.Children[0]);
        Assert.AreSame(stack, first.Parent);
        Assert.AreSame(owner, owned.Parent);

        stack.Children.RemoveAt(0);
        Assert.IsNull(first.Parent);
        Assert.HasCount(1, stack.Children);
    }

    [TestMethod]
    public void ReplaceChild_StoresTheChildAndReportsTheChange()
    {
        var first = new TextBlock("first");
        var second = new TextBlock("second");
        var host = new Host();

        Assert.IsTrue(host.Set(first));
        Assert.IsFalse(host.Set(first));
        Assert.AreSame(host, first.Parent);

        Assert.IsTrue(host.Set(second));
        Assert.IsNull(first.Parent);
        Assert.AreSame(host, second.Parent);
        Assert.AreSame(second, host.Child);

        Assert.IsTrue(host.Set(null));
        Assert.IsNull(second.Parent);
        Assert.IsNull(host.Child);
    }

    private sealed class Host : Visual
    {
        private Visual? _child;

        public Visual? Child => _child;

        public bool Set(Visual? child) => ReplaceChild(ref _child, child);
    }
}
