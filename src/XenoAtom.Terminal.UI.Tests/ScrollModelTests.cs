// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Scrolling;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class ScrollModelTests
{
    [TestMethod]
    public void ScrollModel_DoesNotThrow_WhenVersionIsReadThenScrollChangesDuringPrepareChildren()
    {
        var visual = new ReadThenChangeScrollVisual();

        using var driver = new TerminalAppTestDriver(visual, TerminalHostKind.Fullscreen, new TerminalSize(10, 5));

        driver.Tick();

        Assert.IsTrue(visual.Prepared, "Expected the visual to run PrepareChildren during layout.");
        Assert.AreEqual(1, visual.Scroll.OffsetY, "Expected the scroll change made during PrepareChildren to apply.");
        Assert.AreEqual(1, visual.ChangedCount, "Expected tracking-time scroll changes to raise one deferred change notification.");
    }

    [TestMethod]
    public void ListenerThatReadsAValueBoundToTheVersion_DoesNotStopAScrollHalfway()
    {
        var owner = new TextBlock("owner");
        var model = new ScrollModel(owner);
        model.SetViewport(20, 5);
        model.SetExtent(20, 100);
        var version = new State<int>(0);
        version.BindValue(((ScrollModel.IBindings)model).Version);
        using var app = new LayoutTestApp(owner);
        var changes = 0;
        model.Changed += () => changes++;
        var manager = BindingManager.Current;
        manager.ValueChanged += ReadVersion;
        try
        {
            using var scope = manager.StartTracking();
            model.SetOffset(0, 4);
        }
        finally
        {
            manager.ValueChanged -= ReadVersion;
        }

        Assert.AreEqual(4, model.OffsetY);
        Assert.AreEqual(model.Version, version.Value);
        Assert.AreEqual(1, changes);

        void ReadVersion(Binding binding)
        {
            if (binding.Accessor.Name == nameof(ScrollModel.OffsetY))
            {
                _ = version.Value;
            }
        }
    }

    [TestMethod]
    public void EveryValue_IsFollowedByWhatReadsIt()
    {
        var owner = new TextBlock("owner");
        var scroll = CreateScrollModel(owner);
        using var app = new LayoutTestApp(new VStack(
            owner,
            new TextBlock(() => $"offset x {scroll.OffsetX}"),
            new TextBlock(() => $"offset y {scroll.OffsetY}"),
            new TextBlock(() => $"viewport width {scroll.ViewportWidth}"),
            new TextBlock(() => $"viewport height {scroll.ViewportHeight}"),
            new TextBlock(() => $"extent width {scroll.ExtentWidth}"),
            new TextBlock(() => $"extent height {scroll.ExtentHeight}")));

        scroll.SetOffset(3, 7);
        scroll.SetViewport(11, 6);
        scroll.SetExtent(41, 21);
        app.Settle();

        string[] expected = ["offset x 3", "offset y 7", "viewport width 11", "viewport height 6", "extent width 41", "extent height 21"];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], app.Row(i + 1));
        }
    }

    [TestMethod]
    public void OffsetClampedByASmallerExtent_IsFollowed()
    {
        var owner = new TextBlock("owner");
        var scroll = CreateScrollModel(owner);
        scroll.SetOffset(30, 15);
        using var app = new LayoutTestApp(new VStack(owner, new TextBlock(() => $"{scroll.OffsetX},{scroll.OffsetY}")));

        scroll.SetExtent(12, 6);
        app.Settle();

        Assert.AreEqual("2,1", app.Row(1));
    }

    [TestMethod]
    public void ReaderOfOneAxis_DoesNotRunForTheOther()
    {
        var owner = new TextBlock("owner");
        var scroll = CreateScrollModel(owner);
        var runs = 0;
        using var app = new LayoutTestApp(new VStack(
            owner,
            new TextBlock(() =>
            {
                runs++;
                return $"{scroll.OffsetX}";
            })));
        var before = runs;

        scroll.SetOffset(0, 7);
        app.Settle();

        Assert.AreEqual(before, runs);
    }

    [TestMethod]
    public void OffsetReadBeforeItIsClamped_IsReadAgain_WhenOnlyTheOtherAxisWasReadSince()
    {
        var visual = new ClampingVisual();
        using var app = new LayoutTestApp(visual, 40, 12);

        Assert.AreEqual(8, visual.Scroll.OffsetY);
        Assert.AreEqual(8, visual.ArrangedTop);
    }

    [TestMethod]
    public void Version_ChangesWithEveryChange()
    {
        var scroll = CreateScrollModel(new TextBlock("owner"));
        var versions = new HashSet<int> { scroll.Version };

        scroll.SetOffset(1, 0);
        Assert.IsTrue(versions.Add(scroll.Version));
        scroll.SetOffset(0, 1);
        Assert.IsTrue(versions.Add(scroll.Version));
        scroll.SetOffset(0, 0);
        Assert.IsTrue(versions.Add(scroll.Version));
        scroll.SetOffset(0, 0);
        Assert.IsFalse(versions.Add(scroll.Version));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ChangeOnAnotherThread_IsRefusedAsAWhole(bool attached)
    {
        var owner = new TextBlock("owner");
        var scroll = CreateScrollModel(owner);
        var label = new TextBlock(() => $"{scroll.OffsetY}");
        using var app = new LayoutTestApp(attached ? new VStack(label, owner) : label);

        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => scroll.SetOffset(0, 7)));

        Assert.AreEqual(0, scroll.OffsetY);
        scroll.SetOffset(0, 7);
        app.Settle();
        Assert.AreEqual("7", app.Row(0));
    }

    [TestMethod]
    public void ChangeOnAnotherThread_AfterTheOwnerLeftTheApp_IsRefused()
    {
        var owner = new TextBlock("owner");
        var scroll = CreateScrollModel(owner);
        var parent = new VStack(owner);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{scroll.OffsetY}"), parent));
        parent.Children.Remove(owner);
        app.Settle();

        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => scroll.SetOffset(0, 7)));

        Assert.AreEqual(0, scroll.OffsetY);
        scroll.SetOffset(0, 7);
        app.Settle();
        Assert.AreEqual("7", app.Row(0));
    }

    [TestMethod]
    public void ChangeRefusedByAValueBoundToTheVersion_IsRefusedAsAWhole()
    {
        var owner = new TextBlock("owner");
        var scroll = CreateScrollModel(owner);
        var version = new State<int>(-1);
        version.BindValue(((ScrollModel.IBindings)scroll).Version);
        using var app = new LayoutTestApp(owner);
        var changes = 0;
        scroll.Changed += () => changes++;
        using (BindingManager.Current.StartTracking())
        {
            _ = version.Value;
            Assert.Throws<InvalidOperationException>(() => scroll.SetOffset(0, 4));
        }

        Assert.AreEqual(0, scroll.OffsetY);
        Assert.AreEqual(version.Value, scroll.Version);

        scroll.SetOffset(0, 4);

        Assert.AreEqual(4, scroll.OffsetY);
        Assert.AreEqual(version.Value, scroll.Version);
        Assert.AreEqual(1, changes);
    }

    private static ScrollModel CreateScrollModel(Visual owner)
    {
        var scroll = new ScrollModel(owner);
        scroll.SetExtent(40, 20);
        scroll.SetViewport(10, 5);
        return scroll;
    }

    /// <summary>Reads the vertical offset, clamps it to a larger viewport, then reads the horizontal one.</summary>
    private sealed class ClampingVisual : Visual
    {
        public ClampingVisual()
        {
            Scroll = CreateScrollModel(this);
            Scroll.SetOffset(0, 15);
        }

        public ScrollModel Scroll { get; }

        public int ArrangedTop { get; private set; }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(new Size(10, 12));

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            ArrangedTop = Scroll.OffsetY;
            Scroll.SetViewport(finalRect.Width, finalRect.Height);
            _ = Scroll.OffsetX;
        }
    }

    private sealed class ReadThenChangeScrollVisual : Visual, IScrollable
    {
        public ReadThenChangeScrollVisual()
        {
            Scroll = new ScrollModel(this);
            Scroll.Changed += () => ChangedCount++;
        }

        public ScrollModel Scroll { get; }

        public bool Prepared { get; private set; }

        public int ChangedCount { get; private set; }

        protected override void PrepareChildren()
        {
            if (Prepared)
            {
                return;
            }

            Prepared = true;
            _ = Scroll.Version;
            Scroll.SetViewport(1, 1);
            Scroll.SetExtent(1, 3);
            Scroll.SetOffset(0, 1);
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
            => SizeHints.Fixed(constraints.Clamp(new Size(1, 1)));
    }
}
