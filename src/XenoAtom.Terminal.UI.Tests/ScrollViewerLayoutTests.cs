// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Scrolling;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class ScrollViewerLayoutTests
{
    [TestMethod]
    public void ScrollViewer_Stretches_Content_To_Viewport_When_NoHorizontalScrolling()
    {
        var content = new VStack("Hello").VerticalAlignment(Align.Stretch);
        var scroll = new ScrollViewer(content);

        var root = new DockLayout().Content(scroll);

        root.Measure(new Size(80, 20));
        root.Arrange(new Rectangle(0, 0, 80, 20));

        Assert.AreEqual(80, content.Bounds.Width);
        Assert.AreEqual(20, content.Bounds.Height);
    }

    [TestMethod]
    public void ScrollViewer_Updates_Viewport_Width_After_Resize()
    {
        var content = new VStack("Hello");
        var scroll = new ScrollViewer(content);

        var root = new DockLayout().Content(scroll);

        root.Measure(new Size(80, 20));
        root.Arrange(new Rectangle(0, 0, 80, 20));
        Assert.AreEqual(80, content.Bounds.Width);

        root.Measure(new Size(81, 20));
        root.Arrange(new Rectangle(0, 0, 81, 20));
        Assert.AreEqual(81, content.Bounds.Width);
    }

    [TestMethod]
    public void ScrollViewer_DoesNot_Show_HorizontalScrollBar_When_Only_Width_Reduces_From_VerticalScrollBar()
    {
        var content = new WrapLikeVisual(totalCells: 61);

        var scroll = new ScrollViewer(content)
        {
            HorizontalAlignment = Align.Stretch,
            VerticalAlignment = Align.Stretch,
        };

        scroll.Measure(new Size(20, 3));
        scroll.Arrange(new Rectangle(0, 0, 20, 3));

        var bars = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().ToArray();
        Assert.HasCount(2, bars, "Expected ScrollViewer to have both internal scroll bars.");

        var v = bars.Single(b => b.Orientation == Orientation.Vertical);
        var h = bars.Single(b => b.Orientation == Orientation.Horizontal);

        Assert.IsTrue(v.IsVisible, "Expected content to overflow vertically (wrapping increases height).");
        Assert.IsFalse(h.IsVisible, "Horizontal bar should not appear due to the vertical bar reducing viewport width by 1.");
    }

    [TestMethod]
    public void ScrollViewer_Uses_Content_Scroll_Model_When_Available()
    {
        var content = new ScrollableVisual();
        var scroll = new ScrollViewer(content)
        {
            HorizontalAlignment = Align.Stretch,
            VerticalAlignment = Align.Stretch,
        };

        scroll.Measure(new Size(10, 5));
        scroll.Arrange(new Rectangle(0, 0, 10, 5));

        var bars = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().ToArray();
        var v = bars.Single(b => b.Orientation == Orientation.Vertical);
        var h = bars.Single(b => b.Orientation == Orientation.Horizontal);

        Assert.IsTrue(v.IsVisible, "Expected vertical scroll bar for oversized content.");
        Assert.IsTrue(h.IsVisible, "Expected horizontal scroll bar for oversized content.");

        content.Scroll.SetOffset(3, 2);
        Assert.AreEqual(3, scroll.HorizontalOffset);
        Assert.AreEqual(2, scroll.VerticalOffset);
    }

    [TestMethod]
    public void ScrollViewer_Hides_ContentScrollModel_VerticalBar_When_Content_Fits_Without_The_Bar()
    {
        var content = new ScrollableWrapVisual(totalCells: 60);
        var scroll = new ScrollViewer(content)
        {
            HorizontalAlignment = Align.Stretch,
            VerticalAlignment = Align.Stretch,
        };

        scroll.Measure(new Size(20, 2));
        scroll.Arrange(new Rectangle(0, 0, 20, 2));

        var verticalBar = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
        Assert.IsTrue(verticalBar.IsVisible, "The first layout should need vertical scrolling.");

        scroll.Measure(new Size(20, 3));
        scroll.Arrange(new Rectangle(0, 0, 20, 3));

        Assert.IsFalse(verticalBar.IsVisible, "A vertical bar should not stay visible only because the bar narrows wrapping content.");
        Assert.AreEqual(2, content.ArrangeCount, "The bar is decided before the content is arranged.");
    }

    [TestMethod]
    public void ScrollViewer_ContentViewport_Excludes_Visible_VerticalBar_When_Avoiding_SelfInduced_Bars()
    {
        var content = new ScrollableWrapVisual(totalCells: 60);
        var scroll = new ScrollViewer(content);

        scroll.Measure(new Size(20, 2));
        scroll.Arrange(new Rectangle(0, 0, 20, 2));

        var verticalBar = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
        Assert.IsTrue(verticalBar.IsVisible);
        Assert.AreEqual(19, scroll.ViewportWidth, "The content viewport should exclude the visible scroll bar.");
        Assert.AreEqual(19, content.Bounds.Width, "Content should not be arranged underneath the visible scroll bar.");
    }

    [TestMethod]
    public void ScrollViewer_AlwaysVisible_VerticalBar_Uses_Final_Viewport_In_One_Pass()
    {
        var content = new ScrollableWrapVisual(totalCells: 60);
        var scroll = new ScrollViewer(content)
        {
            HorizontalScrollEnabled = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always,
        };

        scroll.Measure(new Size(20, 2));
        scroll.Arrange(new Rectangle(0, 0, 20, 2));

        var verticalBar = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
        Assert.IsTrue(verticalBar.IsVisible);
        Assert.AreEqual(19, scroll.ViewportWidth);
        Assert.AreEqual(19, content.Bounds.Width);
        Assert.AreEqual(1, content.ArrangeCount, "Fixed scroll bar visibility should not require a convergence pass.");
        CollectionAssert.AreEqual(new[] { 19 }, content.RequestedWidths.Distinct().ToArray(), "No other width than the final one matters.");
    }

    [TestMethod]
    public void ScrollViewer_AlwaysVisible_Bar_Does_Not_Force_Scrolling_When_Content_Fits()
    {
        var content = new VStack("Hello").VerticalAlignment(Align.Stretch);
        var scroll = new ScrollViewer(content)
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Always,
        };

        scroll.Measure(new Size(10, 5));
        scroll.Arrange(new Rectangle(0, 0, 10, 5));

        var verticalBar = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
        Assert.IsTrue(verticalBar.IsVisible);
        Assert.AreEqual(9, content.Bounds.Width);
        Assert.AreEqual(5, content.Bounds.Height);
    }

    [TestMethod]
    public void ScrollViewer_AlwaysVisible_Bars_Reserve_Both_Axes_In_One_Pass()
    {
        var content = new ScrollableVisual();
        var scroll = new ScrollViewer(content)
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always,
        };

        scroll.Measure(new Size(10, 5));
        scroll.Arrange(new Rectangle(0, 0, 10, 5));

        var bars = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().ToArray();
        Assert.IsTrue(bars.Single(b => b.Orientation == Orientation.Vertical).IsVisible);
        Assert.IsTrue(bars.Single(b => b.Orientation == Orientation.Horizontal).IsVisible);
        Assert.AreEqual(9, scroll.ViewportWidth);
        Assert.AreEqual(4, scroll.ViewportHeight);
        Assert.AreEqual(1, content.ArrangeCount, "Fixed scroll bar visibility should not require a convergence pass.");
    }

    [TestMethod]
    public void ScrollViewer_Hidden_Bars_Preserve_ContentModel_Scrolling()
    {
        var content = new ScrollableVisual();
        var scroll = new ScrollViewer(content)
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        };

        scroll.Measure(new Size(10, 5));
        scroll.Arrange(new Rectangle(0, 0, 10, 5));

        var bars = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().ToArray();
        Assert.IsFalse(bars.Single(b => b.Orientation == Orientation.Vertical).IsVisible);
        Assert.IsFalse(bars.Single(b => b.Orientation == Orientation.Horizontal).IsVisible);
        Assert.AreEqual(10, scroll.ViewportWidth);
        Assert.AreEqual(5, scroll.ViewportHeight);

        content.Scroll.SetOffset(3, 2);
        Assert.AreEqual(3, scroll.HorizontalOffset);
        Assert.AreEqual(2, scroll.VerticalOffset);
    }

    [TestMethod]
    public void ScrollViewer_Hidden_Bars_Preserve_NonModel_Content_Extent()
    {
        var content = new FixedSizeVisual(30, 20);
        var scroll = new ScrollViewer(content)
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        };

        scroll.Measure(new Size(10, 5));
        scroll.Arrange(new Rectangle(0, 0, 10, 5));

        var bars = scroll.EnumerateVisualsDepthFirst().OfType<ScrollBar>().ToArray();
        Assert.IsFalse(bars.Single(b => b.Orientation == Orientation.Vertical).IsVisible);
        Assert.IsFalse(bars.Single(b => b.Orientation == Orientation.Horizontal).IsVisible);
        Assert.AreEqual(30, content.Bounds.Width);
        Assert.AreEqual(20, content.Bounds.Height);
    }

    private sealed class WrapLikeVisual : Visual
    {
        private readonly int _totalCells;

        public WrapLikeVisual(int totalCells)
        {
            _totalCells = Math.Max(0, totalCells);
            HorizontalAlignment = Align.Stretch;
            VerticalAlignment = Align.Stretch;
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var naturalWidth = Math.Max(0, _totalCells);
            var maxW = constraints.MaxWidth;

            if (maxW == int.MaxValue)
            {
                return SizeHints.Flex(
                    min: new Size(1, 1),
                    natural: new Size(Math.Clamp(naturalWidth, 0, int.MaxValue - 1), 1),
                    max: new Size(Math.Clamp(naturalWidth, 0, int.MaxValue - 1), int.MaxValue),
                    growX: 0,
                    growY: 0,
                    shrinkX: 1,
                    shrinkY: 0);
            }

            var width = Math.Max(1, Math.Min(int.MaxValue - 1, maxW));
            var lines = (naturalWidth + width - 1) / width;
            var height = Math.Max(1, lines);

            return SizeHints.Flex(
                min: new Size(1, 1),
                natural: new Size(width, Math.Clamp(height, 0, int.MaxValue - 1)),
                max: new Size(int.MaxValue, int.MaxValue),
                growX: 0,
                growY: 0,
                shrinkX: 1,
                shrinkY: 0);
        }
    }

    private sealed class ScrollableWrapVisual : Visual, IReflowingScrollable
    {
        private readonly int _totalCells;

        public ScrollableWrapVisual(int totalCells)
        {
            _totalCells = Math.Max(0, totalCells);
            HorizontalAlignment = Align.Stretch;
            VerticalAlignment = Align.Stretch;
            Scroll = new(this);
        }

        public ScrollModel Scroll { get; }

        public int ArrangeCount { get; private set; }

        public List<int> RequestedWidths { get; } = [];

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
            => SizeHints.Fixed(new Size(1, 1));

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            ArrangeCount++;
            Scroll.SetViewport(finalRect.Width, finalRect.Height);
            Scroll.SetExtent(finalRect.Width, GetExtentHeight(finalRect.Width));
        }

        public int GetExtentHeight(int viewportWidth)
        {
            RequestedWidths.Add(viewportWidth);
            var width = Math.Max(1, viewportWidth);
            return Math.Max(1, (_totalCells + width - 1) / width);
        }
    }

    private sealed class ScrollableVisual : Visual, IScrollable
    {
        public ScrollModel Scroll { get; }

        public int ArrangeCount { get; private set; }

        public ScrollableVisual()
        {
            HorizontalAlignment = Align.Stretch;
            VerticalAlignment = Align.Stretch;
            Scroll = new(this);
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
            => SizeHints.Fixed(new Size(1, 1));

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            ArrangeCount++;
            Scroll.SetViewport(finalRect.Width, finalRect.Height);
            Scroll.SetExtent(30, 20);
        }
    }

    private sealed class FixedSizeVisual(int width, int height) : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            _ = constraints;
            return SizeHints.Fixed(new Size(width, height));
        }
    }
}
