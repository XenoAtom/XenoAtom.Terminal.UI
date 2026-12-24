// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests that a layout runs again what missed a write, and only that.
/// </summary>
[TestClass]
public sealed class LayoutSettleTests
{
    [TestMethod]
    public void ValueWrittenInArrange_ReachesAMeasureThatHasRun()
    {
        var width = new State<int>(0);
        var bar = new Bar(() => new Size(width.Value, 1));
        using var app = new LayoutTestApp(new VStack(bar, new ArrangeAction(rect => width.Value = rect.Width / 2)), 30, 4);

        Assert.AreEqual(5, width.Value);
        Assert.AreEqual(5, bar.Bounds.Width);
        Assert.AreEqual("#####", app.Row(0));
    }

    [TestMethod]
    public void ValueWrittenInMeasure_ReachesAMeasureThatFollowsInTheSamePass()
    {
        var width = new State<int>(1);
        var source = new State<int>(3);
        var bar = new Bar(() => new Size(width.Value, 1));
        var writer = new Bar(() =>
        {
            width.Value = source.Value;
            return new Size(1, 1);
        });
        using var app = new LayoutTestApp(new VStack(writer, bar), 30, 4);
        var runs = bar.MeasureCount;

        source.Value = 7;
        app.Settle();

        Assert.AreEqual(7, bar.Bounds.Width);
        Assert.AreEqual(runs + 1, bar.MeasureCount);
        Assert.AreEqual(1, app.App.LastLayoutPassCount);
    }

    [TestMethod]
    public void ValueWrittenInMeasure_AndReadInArrange_NeedsNoOtherPass()
    {
        var source = new State<int>(3);
        var measured = new State<int>(0);
        var seen = 0;
        var visual = new Bar(() => new Size(measured.Value = source.Value, 1), () => seen = measured.Value);
        using var app = new LayoutTestApp(new VStack(visual), 30, 4);
        var runs = visual.MeasureCount;

        source.Value = 7;
        var frames = app.Settle();

        Assert.AreEqual(7, seen);
        Assert.AreEqual(1, frames);
        Assert.AreEqual(runs + 1, visual.MeasureCount);
        Assert.AreEqual(1, app.App.LastLayoutPassCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void VisualMeasuredAgainInArrange_AfterAWrite_StillReachesTheSizeOfItsParent(bool sameConstraints)
    {
        var height = new State<int>(1);
        var parent = new RemeasuringHost(new Bar(() => new Size(5, height.Value)), sameConstraints);
        var below = new TextBlock("below");
        using var app = new LayoutTestApp(new VStack(new ArrangeAction(_ => height.Value = 3), parent, below), 30, 8);

        Assert.AreEqual(3, parent.Bounds.Height);
        Assert.AreEqual(4, below.Bounds.Y);
    }

    [TestMethod]
    public void ChildrenPreparedAgainInArrange_AreMeasured()
    {
        var text = new State<string>("old");
        var root = new HStack(new ArrangeAction(_ => text.Value = "a longer text"), new PreparedText(text));
        using var app = new LayoutTestApp(root, 30, 4);

        Assert.Contains("a longer text", app.Row(0));
    }

    [TestMethod]
    public void ChildReplacedByAnEventDuringAPass_IsShown()
    {
        var header = new Header { Left = new TextBlock("old") };
        var replaced = false;
        var trigger = new ArrangeAction(_ => BindingManager.Current.RunAfterTracking(() =>
        {
            if (!replaced)
            {
                replaced = true;
                header.Left = new TextBlock("a longer text");
            }
        }));
        using var app = new LayoutTestApp(new VStack(header, trigger), 30, 4);

        Assert.Contains("a longer text", app.Row(0));
    }

    [TestMethod]
    public void ChildAttachedWhileRendering_IsShown()
    {
        var host = new RenderAttachingHost();
        using var app = new LayoutTestApp(new VStack(host), 30, 4);

        Assert.AreEqual("late", app.Row(0));
    }

    [TestMethod]
    public void LayoutThatNeverSettles_StopsAndStaysResponsive()
    {
        // The bar takes the width that makes the publisher ask for another one.
        var width = new State<int>(0);
        var bar = new Bar(() => new Size(width.Value, 1));
        var publisher = new ArrangeAction(rect => width.Value = rect.Width > 20 ? 25 : 0) { HorizontalAlignment = Align.Stretch };
        var text = new State<string>("before");
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => text.Value), new SplitHost(bar, publisher)), 40, 4);

        Assert.AreEqual("before", app.Row(0));
        Assert.AreEqual(0, app.Settle());

        text.Value = "after";
        app.Settle();
        Assert.AreEqual("after", app.Row(0));
    }

    [TestMethod]
    public void MeasureThatNeverSettles_StillGetsBounds()
    {
        // Every Measure of the host changes the width that its child has already used.
        var width = new State<int>(1);
        var bar = new Bar(() => new Size(width.Value, 1));
        var host = new MeasureActionHost(bar, () => width.Value = width.Value == 1 ? 2 : 1);
        using var app = new LayoutTestApp(new VStack(host), 30, 4);

        Assert.IsGreaterThan(0, bar.Bounds.Width);
        Assert.AreEqual(8, app.App.LastLayoutPassCount);
        Assert.AreEqual(0, app.Settle());
    }

    [TestMethod]
    public void ListChangedByTheUpdateThatReadsIt_RunsTheUpdateAgain()
    {
        var items = new BindableList<string>();
        var text = new TextBlock();
        text.Update(block =>
        {
            block.Text = $"count={items.Count}";
            if (items.Count == 0)
            {
                items.Add("first");
            }
        });
        using var app = new LayoutTestApp(new VStack(text), 30, 4);

        Assert.AreEqual("count=1", app.Row(0));
    }

    [TestMethod]
    public void ListFilledAgainInEveryArrange_Settles()
    {
        var rows = new BindableList<int>();
        var visual = new ArrangeAction(rect =>
        {
            if (rows.Count > 0)
            {
                rows.Clear();
            }

            rows.Add(rect.Width);
        });
        var text = new State<string>("a");
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => text.Value), visual), 30, 4);

        text.Value = "another text";
        app.Settle();

        Assert.IsLessThanOrEqualTo(2, app.App.LastLayoutPassCount);
        Assert.AreEqual(1, rows.Count);
    }

    [TestMethod]
    public void ListChangedByAChild_MeasuresTheParentThatReadIt()
    {
        var items = new BindableList<string>();
        var child = new Bar(() =>
        {
            if (items.Count == 0)
            {
                items.Add("first");
            }

            return new Size(1, 1);
        });
        var host = new CountHost(items, child);
        using var app = new LayoutTestApp(new VStack(host), 30, 4);

        Assert.AreEqual(1, host.MeasuredCount);
    }

    [TestMethod]
    public void ParentThatMeasuresItsChildTwice_AroundAWrite_UsesTheNewSize()
    {
        var width = new State<int>(2);
        var host = new WidthThenHeightHost(new Bar(() => new Size(width.Value, 1)), () => width.Value = 8);
        using var app = new LayoutTestApp(new VStack(host).HorizontalAlignment(Align.Start), 30, 4);

        Assert.AreEqual(8, host.MeasureHints.Natural.Width);
    }

    [TestMethod]
    public void TextChange_IsShownInOneFrame()
    {
        var text = new State<string>("short");
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => text.Value), new TextBlock("other")), 30, 4);

        text.Value = "a longer text";

        Assert.IsTrue(app.Tick());
        Assert.AreEqual("a longer text", app.Row(0));
        Assert.IsFalse(app.Tick());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(3)]
    public void ScrollStep_AfterOtherLayouts_IsShown(int otherLayouts)
    {
        var text = new State<string>("a");
        var viewer = new ScrollViewer(new VStack(Enumerable.Range(0, 50).Select(static i => (Visual)new TextBlock($"row {i:000}")).ToArray()));
        using var app = new LayoutTestApp(new DockLayout().Top(new TextBlock(() => text.Value)).Content(viewer), 30, 8);
        for (var i = 0; i < otherLayouts; i++)
        {
            text.Value = $"b{i}";
            app.Settle();
        }

        for (var offset = 1; offset <= 3; offset++)
        {
            viewer.VerticalOffset = offset;
            app.Settle();
            Assert.StartsWith($"row {offset:000}", app.Row(1));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CaretText_WrittenByAnUpdateOfTheEditor_IsShownInFull(bool scrollable)
    {
        var caret = new State<string?>("Ln 1, Col 1");
        var editor = new CodeEditor("abcdefghijklmnopqrstuvwxyz");
        editor.Update(_ => caret.Value = $"Ln {editor.Line}, Col {editor.Column}");
        Visual content = scrollable ? new Border(editor.Stretch().Scrollable()).Stretch() : editor;
        using var app = new LayoutTestApp(new DockLayout().Content(content).Bottom(new Footer().Left(new TextBlock(caret))), 40, 8);
        app.App.Focus(editor);
        app.Settle();

        for (var column = 2; column <= 12; column++)
        {
            app.SendKey(TerminalKey.Right);
            Assert.AreEqual($"Ln 1, Col {column}", app.Row(7));
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(6)]
    [DataRow(40)]
    public void DocumentFlow_WithWrappedText_Settles(int maxWords)
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 60; i++)
        {
            var text = $"Paragraph {i:000} " + string.Join(' ', Enumerable.Repeat("word", i % maxWords));
            flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().AddParagraph(text) });
        }

        using var app = new LayoutTestApp(flow, 60, 20);
        for (var width = 58; width >= 40; width -= 6)
        {
            app.Resize(width, 20);
            Assert.IsLessThanOrEqualTo(3, app.App.LastLayoutPassCount, $"width {width}");
        }
    }

    /// <summary>A visual with a computed size, drawn with '#'.</summary>
    private sealed class Bar(Func<Size> size, Action? arrange = null) : Visual
    {
        public int MeasureCount { get; private set; }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            MeasureCount++;
            return SizeHints.Fixed(size());
        }

        protected override void ArrangeCore(in Rectangle finalRect) => arrange?.Invoke();

        protected override void RenderOverride(CellBuffer buffer)
        {
            for (var x = Bounds.X; x < Bounds.Right; x++)
            {
                buffer.SetCell(x, Bounds.Y, new Rune('#'), Style.None);
            }
        }
    }

    /// <summary>A visual of 10x1 cells that runs an action when it is arranged.</summary>
    private sealed class ArrangeAction(Action<Rectangle> action) : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(new Size(10, 1));

        protected override void ArrangeCore(in Rectangle finalRect) => action(finalRect);
    }

    /// <summary>Hosts a child, and runs an action after it has measured it.</summary>
    private sealed class MeasureActionHost : Visual
    {
        private readonly Visual _child;
        private readonly Action _measured;

        public MeasureActionHost(Visual child, Action measured)
        {
            _child = child;
            _measured = measured;
            AttachChild(child);
        }

        protected override int ChildrenCount => 1;

        protected override Visual GetChild(int index) => _child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var hints = _child.Measure(constraints);
            using (BindingManager.Current.SuppressReadTracking())
            {
                _measured();
            }

            return hints;
        }

        protected override void ArrangeCore(in Rectangle finalRect) => _child.Arrange(finalRect);
    }

    /// <summary>Reads the size of a list, then measures a child.</summary>
    private sealed class CountHost : Visual
    {
        private readonly BindableList<string> _items;
        private readonly Visual _child;

        public CountHost(BindableList<string> items, Visual child)
        {
            _items = items;
            _child = child;
            AttachChild(child);
        }

        public int MeasuredCount { get; private set; }

        protected override int ChildrenCount => 1;

        protected override Visual GetChild(int index) => _child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            MeasuredCount = _items.Count;
            return _child.Measure(constraints);
        }
    }

    /// <summary>Asks its child for a width, runs an action, then measures the child under a narrower constraint for its height.</summary>
    private sealed class WidthThenHeightHost : Visual
    {
        private readonly Visual _child;
        private readonly Action _between;

        public WidthThenHeightHost(Visual child, Action between)
        {
            _child = child;
            _between = between;
            AttachChild(child);
        }

        protected override int ChildrenCount => 1;

        protected override Visual GetChild(int index) => _child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var width = _child.Measure(constraints).Natural.Width;
            _between();
            var height = _child.Measure(new LayoutConstraints(0, 20, 0, constraints.MaxHeight)).Natural.Height;
            return SizeHints.Fixed(new Size(width, height));
        }

        protected override void ArrangeCore(in Rectangle finalRect) => _child.Arrange(finalRect);
    }

    /// <summary>Measures its child a second time when it is arranged.</summary>
    private sealed class RemeasuringHost : Visual
    {
        private readonly Visual _child;
        private readonly bool _sameConstraints;
        private LayoutConstraints _measureConstraints;

        public RemeasuringHost(Visual child, bool sameConstraints)
        {
            _child = child;
            _sameConstraints = sameConstraints;
            AttachChild(child);
        }

        protected override int ChildrenCount => 1;

        protected override Visual GetChild(int index) => _child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => _child.Measure(_measureConstraints = constraints);

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            _child.Measure(_sameConstraints ? _measureConstraints : new LayoutConstraints(0, finalRect.Width, 0, 10));
            _child.Arrange(finalRect);
        }
    }

    /// <summary>Replaces its text block in PrepareChildren.</summary>
    private sealed class PreparedText(State<string> text) : Visual
    {
        private TextBlock? _child;

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index) => _child!;

        protected override void PrepareChildren()
        {
            if (_child is not null)
            {
                DetachChild(_child);
            }

            _child = new TextBlock(text.Value);
            AttachChild(_child);
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => _child!.Measure(constraints);

        protected override void ArrangeCore(in Rectangle finalRect) => _child!.Arrange(finalRect);
    }

    /// <summary>Attaches its child the first time it is drawn.</summary>
    private sealed class RenderAttachingHost : Visual
    {
        private TextBlock? _child;

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index) => _child!;

        protected override void RenderOverride(CellBuffer buffer)
        {
            if (_child is null)
            {
                _child = new TextBlock("late");
                AttachChild(_child);
            }
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
            => _child?.Measure(constraints) ?? SizeHints.Fixed(new Size(10, 1));

        protected override void ArrangeCore(in Rectangle finalRect) => _child?.Arrange(finalRect);
    }

    /// <summary>Gives the first child the width that it asks for, and the rest to the second.</summary>
    private sealed class SplitHost : Visual
    {
        private readonly Visual _first;
        private readonly Visual _second;

        public SplitHost(Visual first, Visual second)
        {
            HorizontalAlignment = Align.Stretch;
            _first = first;
            _second = second;
            AttachChild(first);
            AttachChild(second);
        }

        protected override int ChildrenCount => 2;

        protected override Visual GetChild(int index) => index == 0 ? _first : _second;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            _first.Measure(constraints);
            _second.Measure(constraints);
            return SizeHints.Fixed(new Size(constraints.MaxWidth, 1));
        }

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            var width = Math.Min(finalRect.Width, _first.DesiredSize.Width);
            _first.Arrange(new Rectangle(finalRect.X, finalRect.Y, width, 1));
            _second.Arrange(new Rectangle(finalRect.X + width, finalRect.Y, finalRect.Width - width, 1));
        }
    }
}
