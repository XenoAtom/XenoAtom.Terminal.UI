// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.DataGrid;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Scrolling;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests that the offsets of a scroll viewer, of its content and of what is bound to them agree.
/// </summary>
[TestClass]
public sealed class ScrollViewerOffsetTests
{
    [TestMethod]
    [DataRow(nameof(CodeEditor))]
    [DataRow(nameof(TextArea))]
    [DataRow(nameof(DataGridControl))]
    public void ContentScrolledAlongADisabledAxis_IsBroughtBack(string kind)
    {
        var lines = Enumerable.Range(0, 40).Select(static i => $"R{i:00} {new string('x', 45)}").ToArray();
        Visual content = kind switch
        {
            nameof(CodeEditor) => new CodeEditor(string.Join('\n', lines)) { WordWrap = false },
            nameof(TextArea) => new TextArea(string.Join('\n', lines)) { WordWrap = false },
            _ => new DataGridControl { Document = CreateDocument(lines) },
        };
        var model = ((IScrollable)content).Scroll;
        var viewer = new ScrollViewer(content) { HorizontalScrollEnabled = false };
        using var app = new LayoutTestApp(viewer, 22, 8);
        var screen = app.Screen;

        model.SetOffset(7, 0);
        app.Settle();

        Assert.AreEqual(0, model.OffsetX);
        Assert.AreEqual(0, viewer.HorizontalOffset);
        Assert.AreEqual(screen, app.Screen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BoundOffsets_ThatAParentHasRead_AreBothBroughtIntoRange(bool withModel)
    {
        var (x, y) = (new State<int>(0), new State<int>(0));
        var viewer = new ScrollViewer(CreateContent(withModel));
        viewer.BindHorizontalOffset(x);
        viewer.BindVerticalOffset(y);
        using var app = new LayoutTestApp(new ReadingParent(() => _ = y.Value) { Content = viewer }, 20, 7);

        (x.Value, y.Value) = (999, 999);
        app.Settle();

        Assert.AreEqual(viewer.HorizontalOffset, x.Value);
        Assert.AreEqual(viewer.VerticalOffset, y.Value);
        Assert.IsInRange(0, 60, x.Value);
        Assert.IsInRange(1, 60, y.Value);
        Assert.AreEqual(0, app.Settle());
    }

    [TestMethod]
    public void ValueBoundToAnOffset_ThatAParentHasRead_FollowsTheCorrection()
    {
        var viewer = new ScrollViewer(CreateContent(withModel: false)) { VerticalOffset = 999 };
        var y = new State<int>(0);
        y.BindValue(((ScrollViewer.IBindings)viewer).VerticalOffset);
        using var app = new LayoutTestApp(new ReadingParent(() => _ = y.Value) { Content = viewer }, 20, 7);

        Assert.IsLessThan(999, viewer.VerticalOffset);
        Assert.AreEqual(viewer.VerticalOffset, y.Value);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OffsetsBoundToTheSameState_AgreeWithTheContent(bool withModel)
    {
        // The horizontal offset has to be 0, and the vertical one is the same value.
        var shared = new State<int>(0);
        var content = CreateContent(withModel);
        var viewer = new ScrollViewer(content) { HorizontalScrollEnabled = false };
        viewer.BindHorizontalOffset(shared);
        viewer.BindVerticalOffset(shared);
        using var app = new LayoutTestApp(viewer, 20, 7);

        shared.Value = 7;
        app.Settle();

        Assert.AreEqual(0, shared.Value);
        Assert.AreEqual(0, viewer.HorizontalOffset);
        Assert.AreEqual(0, viewer.VerticalOffset);
        Assert.Contains("row 00", app.Row(0));
        Assert.AreEqual(0, (content as IScrollable)?.Scroll.OffsetY ?? 0);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void HandlerOfTheCorrectedOffset_CanScrollAgain(bool withModel, bool bound)
    {
        var y = new State<int>(0);
        var viewer = new ScrollViewer(CreateContent(withModel));
        if (bound)
        {
            viewer.BindVerticalOffset(y);
        }

        using var app = new LayoutTestApp(viewer, 20, 7);
        var redirected = false;
        viewer.OffsetChangedRouted += (_, e) =>
        {
            if (!redirected && e.NewValue < 1000)
            {
                redirected = true;
                viewer.VerticalOffset = 3;
            }
        };

        viewer.VerticalOffset = 1000;
        app.Settle();

        Assert.IsTrue(redirected);
        Assert.AreEqual(3, viewer.VerticalOffset);
        Assert.Contains("row 03", app.Row(0));
        Assert.AreEqual(bound ? 3 : 0, y.Value);
    }

    [TestMethod]
    public void HandlerOfAScrollOfTheContent_CanScrollAgain()
    {
        var list = (ListBox<string>)CreateContent(withModel: true);
        var viewer = new ScrollViewer(list);
        using var app = new LayoutTestApp(viewer, 20, 7);
        viewer.OffsetChangedRouted += (_, e) =>
        {
            if (e.NewValue == 5)
            {
                viewer.VerticalOffset = 8;
            }
        };

        list.Scroll.SetOffset(0, 5);
        app.Settle();

        Assert.AreEqual(8, viewer.VerticalOffset);
        Assert.AreEqual(8, list.Scroll.OffsetY);
        Assert.Contains("row 08", app.Row(0));
    }

    [TestMethod]
    public void HandlerOfAModelClampedByAResize_CanScrollAgain()
    {
        var list = (ListBox<string>)CreateContent(withModel: true);
        var viewer = new ScrollViewer(list);
        using var app = new LayoutTestApp(viewer, 30, 7);
        list.Scroll.SetOffset(0, 53);
        app.Settle();
        var redirected = false;
        list.Scroll.Changed += () =>
        {
            if (!redirected)
            {
                redirected = true;
                list.Scroll.SetOffset(0, 3);
            }
        };

        app.Resize(30, 18);

        Assert.AreEqual(3, list.Scroll.OffsetY);
        Assert.AreEqual(3, viewer.VerticalOffset);
    }

    [TestMethod]
    public void OffsetBoundToAReadOnlyValue_IsWrittenOnlyWhenItChanges()
    {
        var content = CreateContent(withModel: true);
        var viewer = new ScrollViewer(content);
        viewer.BindHorizontalOffset(new Binding<int>(new object(), new BindingAccessor<int>("Zero", static _ => 0, setter: null)));
        using var app = new LayoutTestApp(viewer, 20, 7);

        ((IScrollable)content).Scroll.SetOffset(0, 5);
        app.Settle();

        Assert.AreEqual(0, viewer.HorizontalOffset);
        Assert.AreEqual(5, viewer.VerticalOffset);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ContentScrolledInTheLayoutThatCorrectsABoundOffset_KeepsTheNewOffset(bool attached)
    {
        var content = CreateContent(withModel: true);
        var model = ((IScrollable)content).Scroll;
        model.SetExtent(10, 60);
        model.SetViewport(10, 6);
        model.SetOffset(0, 8);
        var offset = new State<int>(0);
        var viewer = new ScrollViewer(content);
        viewer.BindVerticalOffset(offset);
        var root = new VStack();
        using var app = new LayoutTestApp(root, 20, 6);
        using (BindingManager.Current.StartTracking())
        {
            if (attached)
            {
                root.Children.Add(viewer);
            }

            // The viewer takes the offset of its content, but the value that is bound to it changes after the layout.
            viewer.Measure(new Size(20, 6));
            model.SetOffset(0, 12);
        }

        app.Settle();

        Assert.AreEqual(12, model.OffsetY);
        Assert.AreEqual(12, viewer.VerticalOffset);
        Assert.AreEqual(12, offset.Value);
    }

    [TestMethod]
    public void ContentScrolledBackInTheLayoutThatCorrectsABoundOffset_WritesNothing()
    {
        var content = CreateContent(withModel: true);
        var model = ((IScrollable)content).Scroll;
        model.SetExtent(10, 60);
        model.SetViewport(10, 6);
        model.SetOffset(0, 8);
        var viewer = new ScrollViewer(content);
        viewer.BindVerticalOffset(new Binding<int>(new object(), new BindingAccessor<int>("Zero", static _ => 0, setter: null)));
        using (BindingManager.Current.StartTracking())
        {
            viewer.Measure(new Size(20, 6));
            model.SetOffset(0, 0);
        }

        Assert.AreEqual(0, model.OffsetY);
        Assert.AreEqual(0, viewer.VerticalOffset);
    }

    [TestMethod]
    public void OffsetOfTheContent_IsTakenBeforeTheFirstArrange()
    {
        var list = (ListBox<string>)CreateContent(withModel: true);
        list.Scroll.SetExtent(10, 30);
        list.Scroll.SetViewport(10, 5);
        list.Scroll.SetOffset(0, 8);
        var viewer = new ScrollViewer(list);

        viewer.Measure(new Size(10, 5));

        Assert.AreEqual(8, viewer.VerticalOffset);
    }

    /// <summary>Creates 60 rows of 51 cells, in a control that scrolls by itself or not.</summary>
    private static Visual CreateContent(bool withModel)
    {
        var rows = Enumerable.Range(0, 60).Select(static i => $"row {i:00} {new string('x', 44)}");
        return withModel ? new ListBox<string>(rows) : new VStack(rows.Select(static row => (Visual)new TextBlock(row)).ToArray());
    }

    private static DataGridListDocument<State<string>> CreateDocument(string[] rows)
    {
        var document = new DataGridListDocument<State<string>>();
        document.AddColumn(new DataGridColumnInfo<string>("value", "Value", false, State<string>.Accessor.Value));
        foreach (var row in rows)
        {
            document.AddRow(new State<string>(row));
        }

        return document;
    }

    private sealed class ReadingParent(Action read) : ContentVisual
    {
        protected override void ArrangeCore(in Rectangle finalRect)
        {
            read();
            base.ArrangeCore(finalRect);
        }
    }
}
