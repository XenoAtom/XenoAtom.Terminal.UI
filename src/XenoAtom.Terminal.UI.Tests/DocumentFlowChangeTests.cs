// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Ansi;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Extensions.Markdown;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Styling;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// A flow only measures what has changed. These tests make sure that it notices every change, also of blocks that are out of view.
/// </summary>
[TestClass]
public sealed class DocumentFlowChangeTests
{
    private const int Width = 30;
    private const int Height = 8;

    // Wraps to three rows.
    private static readonly string ThreeRows = new('x', 75);

    [TestMethod]
    [DataRow("text of a visual")]
    [DataRow("computed text of a visual")]
    [DataRow("text of a child")]
    [DataRow("added children")]
    [DataRow("child without a property")]
    [DataRow("update registered later")]
    [DataRow("minimum height")]
    [DataRow("visibility")]
    [DataRow("style of a visual")]
    [DataRow("style of a container")]
    [DataRow("style of the flow")]
    [DataRow("style in a nested flow")]
    [DataRow("computed visual")]
    [DataRow("state read by a created visual")]
    [DataRow("version of a block")]
    [DataRow("version of a content")]
    [DataRow("version of a content with the same block")]
    [DataRow("added blocks")]
    [DataRow("replaced item")]
    [DataRow("nested flow")]
    [DataRow("nested markdown")]
    public void Change_Of_A_Block_Is_Noticed_Wherever_It_Is(string kind)
    {
        foreach (var (place, offset, isFirstShown) in new[] { ("above", 20, false), ("above, shown before", 20, true), ("below", 0, false), ("in view", 3, false) })
        {
            var flow = CreateFlow();
            Action change = static () => { };
            for (var index = 0; index < 40; index++)
            {
                IDocumentFlowContent content = new FlowDocument().AddParagraph($"row {index}");
                if (index == (place == "below" ? 25 : 5))
                {
                    (content, change) = CreateChange(kind, flow, index);
                }

                flow.Items.Add(CreateItem(content));
            }

            using var app = new LayoutTestApp(flow, Width, Height);
            if (isFirstShown)
            {
                ScrollTo(app, flow, 3);
            }

            ScrollTo(app, flow, offset);
            Assert.AreEqual(40, flow.Scroll.ExtentHeight, place);
            var firstRow = app.Row(0);

            change();
            app.Settle();

            Assert.AreEqual(42, flow.Scroll.ExtentHeight, $"The change is not noticed {place}.");
            Assert.AreEqual(firstRow, app.Row(0), $"The view moved after a change {place}.");

            // The last row is shown at the end, not cut off and without empty rows after it.
            ScrollTo(app, flow, int.MaxValue);
            Assert.AreEqual(42 - Height, flow.Scroll.OffsetY, place);
            StringAssert.StartsWith(app.Row(Height - 1), "row 39", place);
        }
    }

    [TestMethod]
    public void Change_Of_A_Hidden_Block_Is_Noticed_Again_And_Again()
    {
        var flow = CreateFlow();
        var text = new TextBlock("x") { Wrap = true };
        flow.Items.Add(CreateItem(new FlowDocument().Add(text)));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);
        ScrollTo(app, flow, 20);

        for (var round = 0; round < 3; round++)
        {
            text.Text = ThreeRows;
            app.Settle();
            Assert.AreEqual(42, flow.Scroll.ExtentHeight);
            Assert.AreEqual(22, flow.Scroll.OffsetY);

            text.Text = "x";
            app.Settle();
            Assert.AreEqual(40, flow.Scroll.ExtentHeight);
            Assert.AreEqual(20, flow.Scroll.OffsetY);
        }
    }

    [TestMethod]
    [DataRow("the visual itself")]
    [DataRow("another visual of the block")]
    [DataRow("a state read by a created visual")]
    [DataRow("the released visual")]
    [DataRow("the released visual of the block")]
    [DataRow("an update of the released visual of the block")]
    [DataRow("a child of the detached visual of the block")]
    public void Height_That_Changes_While_A_Block_Leaves_The_View_Is_Noticed(string kind)
    {
        var text = new TextBlock("x") { Wrap = true };
        var state = new State<string>("x");
        DocumentFlowBlock block = kind switch
        {
            "the visual itself" => new VisualDocumentFlowBlock(new DetachedVisual(static visual => visual.MinHeight = 3)),
            "another visual of the block" => new VisualDocumentFlowBlock(new VStack(text, new DetachedVisual(_ => text.Text = ThreeRows))),
            "a state read by a created visual" => new FactoryBlock(
                () => new VStack(new TextBlock(() => state.Value) { Wrap = true }, new DetachedVisual(_ => state.Value = ThreeRows))),
            "the released visual" => new FactoryBlock(() => text, _ => text.Text = ThreeRows),
            "the released visual of the block" => new FactoryBlock(() => new TextBlock("x"), static visual => visual.MinHeight = 3),
            "an update of the released visual of the block" => new FactoryBlock(
                () => new TextBlock("x"),
                static visual => visual.RegisterDynamicUpdate(static updated => updated.MinHeight = 3)),
            "a child of the detached visual of the block" => new FactoryBlock(() => new VStack(new DetachedVisual(static visual => visual.MinHeight = 3))),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind."),
        };
        var flow = CreateFlow();
        flow.Items.Add(CreateItem(new FlowDocument().Add(block)));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);
        var extentHeight = flow.Scroll.ExtentHeight;

        ScrollTo(app, flow, 20);

        Assert.AreEqual(extentHeight + 2, flow.Scroll.ExtentHeight);
    }

    [TestMethod]
    public void Block_That_Leaves_The_View_Can_Change_And_Scroll()
    {
        var flow = CreateFlow();
        flow.Items.Add(CreateItem(new FlowDocument().Add(new FactoryBlock(() => new TextBlock("x"), visual =>
        {
            visual.MinHeight = 3;
            flow.ScrollToItem(10);
        }))));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);

        ScrollTo(app, flow, 20);

        Assert.AreEqual(42, flow.Scroll.ExtentHeight);
        Assert.AreEqual(12, flow.Scroll.OffsetY);
    }

    [TestMethod]
    [DataRow("is shown there", false)]
    [DataRow("has left the view there", false)]
    [DataRow("is removed there", false)]
    [DataRow("is in a removed flow", false)]
    [DataRow("is shown there", true)]
    [DataRow("has left the view there", true)]
    [DataRow("is removed there", true)]
    [DataRow("is in a removed flow", true)]
    public void Change_Of_A_Hidden_Block_Is_Noticed_When_Another_Flow_Has_Its_Visual(string kind, bool isNested)
    {
        var text = new TextBlock("x") { Wrap = true };
        using var flows = new FlowsWithSameVisual(text, isNested: isNested);
        Assert.AreEqual(40, flows.Flow.Scroll.ExtentHeight);

        switch (kind)
        {
            case "has left the view there":
                ScrollTo(flows.App, flows.OtherFlow, 20);
                break;
            case "is removed there":
                flows.OtherFlow.Items.RemoveAt(0);
                flows.App.Settle();
                break;
            case "is in a removed flow":
                flows.RemoveOtherFlow();
                break;
        }

        text.Text = ThreeRows;
        flows.App.Settle();
        Assert.AreEqual(42, flows.Flow.Scroll.ExtentHeight);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Hidden_Block_Has_The_Styles_Of_Its_Flow_Once_Another_Flow_Lets_Go_Of_Its_Visual(bool isRemoved)
    {
        using var flows = new FlowsWithSameVisual(
            new StyledVisual(),
            static (flow, otherFlow) =>
            {
                flow.SetStyle(new HeightStyle(4));
                otherFlow.SetStyle(new HeightStyle(2));
            });

        if (isRemoved)
        {
            flows.OtherFlow.Items.RemoveAt(0);
            flows.App.Settle();
        }
        else
        {
            ScrollTo(flows.App, flows.OtherFlow, 20);
        }

        Assert.AreEqual(39 + 4, flows.Flow.Scroll.ExtentHeight);

        flows.Flow.SetStyle(new HeightStyle(5));
        flows.App.Settle();
        Assert.AreEqual(39 + 5, flows.Flow.Scroll.ExtentHeight);
        Assert.AreEqual(isRemoved ? 39 : 39 + 2, flows.OtherFlow.Scroll.ExtentHeight);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Layout_Settles_When_Two_Flows_Measure_A_Visual_That_Replaces_Its_Child(bool isShown)
    {
        var visual = new ReplacingVisual();
        using var flows = new FlowsWithSameVisual(visual, static (flow, _) => flow.ItemPadding = new Thickness(1, 0, 1, 0));
        if (!isShown)
        {
            flows.OtherFlow.Scroll.SetOffset(0, 20);
            flows.App.Settle();
        }

        Assert.IsLessThanOrEqualTo(3, flows.App.App.LastLayoutPassCount);

        visual.MinHeight = 3;
        flows.App.Settle();

        Assert.IsLessThanOrEqualTo(3, flows.App.App.LastLayoutPassCount);
        Assert.AreEqual(42, flows.Flow.Scroll.ExtentHeight);
        Assert.AreEqual(42, flows.OtherFlow.Scroll.ExtentHeight);
    }

    [TestMethod]
    [DataRow("measure")]
    [DataRow("arrange")]
    public void Change_That_A_Visual_Makes_While_Another_Flow_Lays_It_Out_Is_Noticed(string phase)
    {
        var isGrowing = new State<bool>(false);
        var visual = phase == "measure"
            ? new GrowingVisual(static constraints => constraints.MaxWidth < Width - 4, static () => false)
            : new GrowingVisual(static _ => false, () => isGrowing.Value);
        using var flows = new FlowsWithSameVisual(visual);
        Assert.AreEqual(40, flows.Flow.Scroll.ExtentHeight);

        flows.OtherFlow.ItemPadding = new Thickness(5, 0, 0, 0);
        isGrowing.Value = true;
        flows.App.Settle();

        Assert.AreEqual(43, flows.Flow.Scroll.ExtentHeight);
    }

    [TestMethod]
    [DataRow("parent")]
    [DataRow("parent of a parent")]
    [DataRow("parent without styles")]
    public void Hidden_Block_Has_The_Styles_Of_The_Place_That_Its_Visual_Moves_To(string kind)
    {
        var visual = new StyledVisual();
        var flow = CreateFlow();
        flow.SetStyle(new HeightStyle(4));
        AddRows(flow, 39);
        flow.Items.Add(CreateItem(new FlowDocument().Add(visual)));
        var place = new VStack();
        place.SetStyle(new HeightStyle(2));
        using var app = new LayoutTestApp(new VStack(flow.MaxHeight(Height), place), Width, 3 * Height);
        Assert.AreEqual(39 + 4, flow.Scroll.ExtentHeight);

        if (kind == "parent")
        {
            place.Children.Add(visual);
        }
        else
        {
            var parent = new VStack(visual);
            app.Settle();
            Assert.AreEqual(39 + 1, flow.Scroll.ExtentHeight);
            if (kind == "parent of a parent")
            {
                place.Children.Add(parent);
            }
        }

        app.Settle();

        Assert.AreEqual(39 + (kind == "parent without styles" ? 1 : 2), flow.Scroll.ExtentHeight);
    }

    [TestMethod]
    public void Visual_That_Leaves_Its_Parent_Announces_Its_Place_Once()
    {
        var visual = new StyledVisual();
        using var flows = new FlowsWithSameVisual(visual);
        var place = visual.WatchPlace();
        var count = 0;
        BindingManager.Current.ValueChanged += Count;
        try
        {
            flows.OtherFlow.Items.RemoveAt(0);
            flows.App.Settle();
        }
        finally
        {
            BindingManager.Current.ValueChanged -= Count;
        }

        Assert.IsNull(visual.Parent);
        Assert.AreEqual(1, count);

        void Count(Binding binding)
        {
            if (binding == place)
            {
                count++;
            }
        }
    }

    [TestMethod]
    [DataRow("place")]
    [DataRow("size")]
    public void Update_Does_Not_Depend_On_What_A_Listener_Reads_When_It_Moves_A_Watched_Visual(string kind)
    {
        var visual = new VStack();
        var binding = kind == "place" ? visual.WatchPlace() : visual.WatchSize();
        var host = new VStack(visual);
        var isChanging = new State<bool>(false);
        var value = new State<int>(0);
        var updater = new TextBlock("text").Update(_ =>
        {
            if (isChanging.Value)
            {
                if (kind == "place")
                {
                    host.Children.Remove(visual);
                }
                else
                {
                    visual.Children.Add(new TextBlock("child"));
                }

                value.Value = 1;
            }
        });
        using var app = new LayoutTestApp(new VStack(host, updater), Width, Height);
        var count = 0;
        BindingManager.Current.ValueChanged += Read;
        try
        {
            isChanging.Value = true;
            app.Settle();
        }
        finally
        {
            BindingManager.Current.ValueChanged -= Read;
        }

        Assert.AreEqual(1, value.Value);
        Assert.AreNotEqual(0, count);

        void Read(Binding changed)
        {
            if (changed == binding)
            {
                count++;
                _ = value.Value;
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Hidden_Block_Has_The_Right_Styles_When_The_Flow_Scrolls_While_Its_Visual_Leaves_Its_Parent(bool isNested)
    {
        var flow = CreateFlow();
        flow.SetStyle(new HeightStyle(4));
        var visual = new StyledVisual();
        visual.Detached = () => flow.ScrollToItem(2);
        AddRows(flow, 39);
        flow.Items.Add(CreateItem(new FlowDocument().Add(visual)));
        var place = new VStack(isNested ? new VStack(visual) : visual);
        place.SetStyle(new HeightStyle(2));
        using var app = new LayoutTestApp(new VStack(flow.MaxHeight(Height), place), Width, 3 * Height);
        Assert.AreEqual(39 + 2, flow.Scroll.ExtentHeight);

        place.Children.Clear();
        app.Settle();

        Assert.AreEqual(39 + (isNested ? 1 : 4), flow.Scroll.ExtentHeight);
    }

    [TestMethod]
    public void Visual_In_The_View_Keeps_Its_Layout_When_Another_Flow_Measures_It()
    {
        var text = new TextBlock("aaaa bbbb cccc dddd eeee") { Wrap = true };
        using var flows = new FlowsWithSameVisual(text, static (flow, _) => flow.ItemPadding = new Thickness(9, 0, 9, 0));
        Assert.AreEqual(39 + 3, flows.Flow.Scroll.ExtentHeight);
        Assert.AreEqual("aaaa bbbb cccc dddd eeee", flows.App.Row(0).TrimEnd(' ', '█', '│', '▲'));
        StringAssert.StartsWith(flows.App.Row(1), "row 0");
    }

    [TestMethod]
    public void Hidden_Block_Does_Not_Keep_A_Flow_That_Has_Shown_Its_Visual()
    {
        using var flows = new FlowsWithSameVisual(new StyledVisual(), static (_, otherFlow) => otherFlow.SetStyle(new HeightStyle(2)));

        var otherFlow = Remove(flows);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(otherFlow.TryGetTarget(out _));
        GC.KeepAlive(flows);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference<DocumentFlow> Remove(FlowsWithSameVisual flows)
        {
            var removed = new WeakReference<DocumentFlow>(flows.OtherFlow);
            flows.OtherFlow.Items.RemoveAt(0);
            flows.App.Settle();
            flows.RemoveOtherFlow();
            return removed;
        }
    }

    [TestMethod]
    public void New_Version_Of_A_Content_Updates_The_Blocks_In_The_View()
    {
        var content = new SameBlockContent();
        var flow = CreateFlow();
        flow.Items.Add(CreateItem(content));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);
        StringAssert.StartsWith(app.Row(0), "x");

        content.Change("updated");
        app.Settle();
        StringAssert.StartsWith(app.Row(0), "updated");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Recycled_Visual_Does_Not_Keep_A_Removed_Document(bool isShown)
    {
        var flow = CreateFlow();
        flow.Items.Add(CreateItem(new FlowDocument().Add(new StateBlock(new State<string>("x")))));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);

        var document = AddThenRemove();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(document.TryGetTarget(out _));
        GC.KeepAlive(app);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference<FlowDocument> AddThenRemove()
        {
            var removed = new FlowDocument().Add(new StateBlock(new State<string>("y")));
            var index = isShown ? 1 : flow.Items.Count;
            flow.Items.Insert(index, CreateItem(removed));
            app.Settle();
            ScrollTo(app, flow, 20);
            flow.Items.RemoveAt(index);
            app.Settle();
            return new WeakReference<FlowDocument>(removed);
        }
    }

    [TestMethod]
    public void Hidden_Block_Is_Changed_While_The_App_Lays_Out()
    {
        var flow = CreateFlow();
        var text = new TextBlock("x") { Wrap = true };
        flow.Items.Add(CreateItem(new FlowDocument().Add(text)));
        AddRows(flow, 39);
        var isLong = new State<bool>(false);
        var other = new TextBlock("status");
        other.Update(_ => text.Text = isLong.Value ? ThreeRows : "x");
        using var app = new LayoutTestApp(new DockLayout().Bottom(other).Content(flow), Width, Height + 1);
        ScrollTo(app, flow, 20);

        isLong.Value = true;
        app.Settle();

        Assert.AreEqual(42, flow.Scroll.ExtentHeight);
        Assert.AreEqual(22, flow.Scroll.OffsetY);
    }

    [TestMethod]
    public void Hidden_Blocks_Have_The_Styles_Of_The_Flow()
    {
        var flow = CreateFlow();
        for (var index = 0; index < 30; index++)
        {
            // A table on its own, and one in a flow that is itself out of view.
            var inner = CreateFlow();
            inner.Items.Add(CreateItem(new FlowDocument().Add(CreateTable())));
            flow.Items.Add(CreateItem(new FlowDocument().Add(CreateTable()).Add(inner)));
        }

        flow.SetStyle(TableStyle.Minimal);
        var host = new Padder(flow) { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
        using var app = new LayoutTestApp(host, Width, Height);
        AssertExtent(rowsPerTable: 4);

        flow.SetStyle(TableStyle.Grid);
        app.Settle();
        AssertExtent(rowsPerTable: 7);

        static Table CreateTable() => new Table().Headers("a", "b").AddRow("1", "2").AddRow("3", "4");

        void AssertExtent(int rowsPerTable)
        {
            Assert.AreEqual(30 * 2 * rowsPerTable, flow.Scroll.ExtentHeight);
            for (var offset = 0; offset < 30 * 2 * rowsPerTable; offset += Height)
            {
                ScrollTo(app, flow, offset);
            }

            Assert.AreEqual(30 * 2 * rowsPerTable, flow.Scroll.ExtentHeight, "The height differs once every table has been shown.");
            ScrollTo(app, flow, 0);
        }
    }

    [TestMethod]
    public void Hidden_Block_Can_Only_Change_On_The_Thread_Of_The_App()
    {
        var flow = CreateFlow();
        var text = new TextBlock("x");
        flow.Items.Add(CreateItem(new FlowDocument().Add(text)));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);
        ScrollTo(app, flow, 20);

        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                text.Text = ThreeRows;
            }
            catch (InvalidOperationException ex)
            {
                exception = ex;
            }
        });
        thread.Start();
        thread.Join();

        Assert.IsNotNull(exception, "A change that the app cannot notice must be refused.");
        Assert.AreEqual("x", text.Text);
    }

    [TestMethod]
    public void Change_Of_A_Detached_Flow_Is_Noticed_Once_It_Is_Attached_Again()
    {
        var flow = CreateFlow();
        var text = new TextBlock("x") { Wrap = true };
        flow.Items.Add(CreateItem(new FlowDocument().Add(text)));
        AddRows(flow, 39);
        var host = new Padder(flow) { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
        using var app = new LayoutTestApp(host, Width, Height);
        ScrollTo(app, flow, 20);

        host.Content = new TextBlock("other");
        app.Settle();
        text.Text = ThreeRows;
        host.Content = flow;
        app.Settle();

        Assert.AreEqual(42, flow.Scroll.ExtentHeight);
        text.Text = "x";
        app.Settle();
        Assert.AreEqual(40, flow.Scroll.ExtentHeight);
    }

    [TestMethod]
    public void Only_New_And_Changed_Blocks_Are_Measured()
    {
        var measured = new List<string>();
        var flow = CreateFlow();
        for (var index = 0; index < 100; index++)
        {
            flow.Items.Add(CreateCountingItem($"row {index}", measured));
        }

        using var app = new LayoutTestApp(flow, Width, Height);
        ScrollTo(app, flow, 50);

        AssertMeasured("adding an item", () => flow.Items.Add(CreateCountingItem("added", measured)), "added");
        AssertMeasured("inserting an item", () => flow.Items.Insert(10, CreateCountingItem("inserted", measured)), "inserted");
        AssertMeasured("replacing an item", () => flow.Items[20] = CreateCountingItem("replaced", measured), "replaced");
        AssertMeasured("removing an item", () => flow.Items.RemoveAt(5));
        AssertMeasured("a limit", () => flow.MaxCapacity = 90);
        AssertMeasured("the spacing", () => flow.ItemSpacing = 1);
        AssertMeasured("a style", () => flow.Items[0] = flow.Items[0] with { BackgroundStyle = Style.None });

        // The width is another one for every block.
        measured.Clear();
        flow.ItemPadding = new Thickness(1, 0, 1, 0);
        app.Settle();
        Assert.AreEqual(90, measured.Distinct().Count());

        void AssertMeasured(string name, Action change, params string[] expected)
        {
            // Another block can come into the view, which is measured when it is shown for the first time.
            app.Settle();
            measured.Clear();
            change();
            app.Settle();
            var visible = Enumerable.Range(0, Height).Select(row => app.Row(row).Trim(' ', '│', '█')).ToArray();
            CollectionAssert.AreEquivalent(expected, measured.Distinct().Except(visible).ToArray(), $"Measured after {name}: {string.Join(", ", measured)}");
        }
    }

    [TestMethod]
    public void View_Stays_When_Items_Change_Above()
    {
        var flow = CreateFlow();
        AddRows(flow, 40);
        using var app = new LayoutTestApp(flow, Width, Height);
        ScrollTo(app, flow, 20);

        AssertStays("an item is inserted", () => flow.Items.Insert(3, CreateItem(new FlowDocument().AddParagraph("new"))), 21);
        AssertStays("an item is removed", () => flow.Items.RemoveAt(0), 20);
        AssertStays("several items change", () =>
        {
            flow.Items.RemoveAt(0);
            flow.Items.RemoveAt(4);
            flow.Items.Insert(7, CreateItem(new FlowDocument().AddParagraph("a").AddParagraph("b").AddParagraph("c")));
        }, 21);
        AssertStays("the oldest items are dropped", () => flow.MaxCapacity = 30, 10);
        AssertStays("something changes below", () => flow.Items.RemoveAt(flow.Items.Count - 1), 10);

        void AssertStays(string name, Action change, int expectedOffset)
        {
            change();
            app.Settle();
            StringAssert.StartsWith(app.Row(0), "row 20", $"The view moved when {name}.");
            Assert.AreEqual(expectedOffset, flow.Scroll.OffsetY, name);
        }
    }

    [TestMethod]
    public void View_Shows_What_Comes_Next_When_Its_First_Items_Are_Removed()
    {
        var flow = CreateFlow();
        AddRows(flow, 60);
        using var app = new LayoutTestApp(flow, Width, Height);
        ScrollTo(app, flow, 20);

        // The rows that remain in the view stay where they are.
        flow.Items.RemoveAt(20);
        app.Settle();
        StringAssert.StartsWith(app.Row(1), "row 21");

        // Nothing remains.
        for (var count = 0; count < 20; count++)
        {
            flow.Items.RemoveAt(15);
        }

        app.Settle();
        StringAssert.StartsWith(app.Row(0), "row 36");
    }

    [TestMethod]
    public void View_Shows_The_Row_It_Has_Scrolled_To_When_Items_Change_In_The_Same_Frame()
    {
        var flow = CreateFlow();
        AddRows(flow, 60);
        using var app = new LayoutTestApp(flow, Width, Height);
        var added = 0;

        flow.ScrollToItem(30);
        Insert(10);
        AssertFirstRow("row 30", "scrolled to an item, then inserted");

        flow.Scroll.ScrollBy(0, 10);
        Insert(35);
        AssertFirstRow("row 40", "scrolled by rows, then inserted");

        Insert(5);
        flow.ScrollToItem(22);
        AssertFirstRow("row 20", "inserted, then scrolled to an item");

        // The view does not move, and the next change has to find it all the same.
        flow.ScrollToItem(22);
        app.Settle();
        Insert(5);
        AssertFirstRow("row 20", "scrolled to the current item, then inserted in the next frame");

        void Insert(int index) => flow.Items.Insert(index, CreateItem(new FlowDocument().AddParagraph($"added {added++}")));

        void AssertFirstRow(string expected, string name)
        {
            app.Settle();
            StringAssert.StartsWith(app.Row(0), expected, name);
        }
    }

    [TestMethod]
    public void View_Stays_At_The_Start_And_At_The_Tail()
    {
        var flow = CreateFlow();
        AddRows(flow, 40);
        using var app = new LayoutTestApp(flow, Width, Height);

        flow.Items.Insert(0, CreateItem(new FlowDocument().AddParagraph("first")));
        app.Settle();
        StringAssert.StartsWith(app.Row(0), "first");

        flow.ScrollToTail();
        app.Settle();
        flow.Items.Insert(3, CreateItem(new FlowDocument().AddParagraph("new")));
        app.Settle();
        StringAssert.StartsWith(app.Row(Height - 1), "row 39");
    }

    [TestMethod]
    public void View_Stays_When_The_Width_Changes()
    {
        var flow = CreateFlow();
        for (var index = 0; index < 40; index++)
        {
            flow.Items.Add(CreateItem(new FlowDocument().AddParagraph($"{index:00} {new string('x', 40)}")));
        }

        using var app = new LayoutTestApp(flow, Width, Height);
        flow.ScrollToItem(20);
        app.Settle();
        StringAssert.StartsWith(app.Row(0), "20 ");

        app.Resize(60, Height);
        StringAssert.StartsWith(app.Row(0), "20 ");
        app.Resize(20, Height);
        StringAssert.StartsWith(app.Row(0), "20 ");
    }

    [TestMethod]
    public void Text_That_Wraps_Because_Of_The_ScrollBar_Can_Be_Scrolled_To_Its_End()
    {
        // One row per item without the scroll bar, two with it.
        var flow = CreateFlow();
        for (var index = 0; index < 40; index++)
        {
            flow.Items.Add(CreateItem(new FlowDocument().AddParagraph($"{index:00}{new string('x', Width - 2)}")));
        }

        using var app = new LayoutTestApp(flow, Width, Height);
        Assert.AreEqual(80, flow.Scroll.ExtentHeight);

        ScrollTo(app, flow, 60);
        Assert.AreEqual(60, flow.Scroll.OffsetY);
        ScrollTo(app, flow, int.MaxValue);
        Assert.AreEqual(80 - Height, flow.Scroll.OffsetY);

        flow.ScrollToItem(25);
        app.Settle();
        Assert.AreEqual(50, flow.Scroll.OffsetY);
        StringAssert.StartsWith(app.Row(0), "25");
    }

    [TestMethod]
    public void Hidden_Blocks_That_Share_A_Visual_Have_Their_Own_Heights()
    {
        var markdown = string.Join("\n\n", Enumerable.Range(0, 60).Select(static index => $"p{index} {string.Join(' ', Enumerable.Repeat("word", index % 7 * 5))}"));
        var control = new MarkdownControl(markdown);
        using var app = new LayoutTestApp(control, Width, Height);
        var flow = app.App.Root.EnumerateVisualsDepthFirst().OfType<DocumentFlow>().Single();
        var extent = flow.Scroll.ExtentHeight;

        var last = -1;
        while (flow.Scroll.OffsetY != last)
        {
            last = flow.Scroll.OffsetY;
            ScrollTo(app, flow, last + Height);
            Assert.AreEqual(extent, flow.Scroll.ExtentHeight, $"The height differs once row {last} has been shown.");
        }

        StringAssert.Contains(app.Screen, "word");
        Assert.AreEqual(extent - Height, last);
    }

    [TestMethod]
    public void Hidden_Blocks_That_Share_A_Visual_Are_Measured_Once_For_Each_Width()
    {
        var updated = new List<string>();
        var flow = CreateFlow();
        for (var index = 0; index < 50; index++)
        {
            flow.Items.Add(CreateItem(new FlowDocument().Add(new SharedVisualBlock($"row {index}", updated))));
        }

        using var app = new LayoutTestApp(flow, Width, Height);

        // With and without the scroll bar, then once more for a visual of its own in the view.
        Assert.IsTrue(updated.Count <= 50 * 2 + Height, $"{updated.Count} updates for 50 blocks.");

        updated.Clear();
        ScrollTo(app, flow, 1);
        CollectionAssert.AreEqual(new[] { "row 8" }, updated);
    }

    [TestMethod]
    public void Block_Can_Use_Another_Visual_After_A_Change()
    {
        var flow = CreateFlow();
        var block = new KeyedBlock { Text = "short", Key = "a" };
        flow.Items.Add(CreateItem(new FlowDocument().Add(block)));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);

        block.Change(ThreeRows, "b");
        app.Settle();
        Assert.AreEqual(42, flow.Scroll.ExtentHeight);
        StringAssert.StartsWith(app.Row(3), "row 0");

        ScrollTo(app, flow, 20);
        block.Change("short", "a");
        app.Settle();
        Assert.AreEqual(40, flow.Scroll.ExtentHeight);
        ScrollTo(app, flow, 0);
        StringAssert.StartsWith(app.Row(0), "short");
        StringAssert.StartsWith(app.Row(1), "row 0");
    }

    [TestMethod]
    public void Block_Can_Scroll_To_The_Current_Row_When_It_Is_Attached()
    {
        var flow = CreateFlow();
        flow.Items.Add(CreateItem(new FlowDocument().Add(new AttachedVisual(() => flow.ScrollToItem(0)))));
        AddRows(flow, 39);
        using var app = new LayoutTestApp(flow, Width, Height);

        Assert.AreEqual(0, flow.Scroll.OffsetY);
        StringAssert.StartsWith(app.Row(1), "row 0");
        StringAssert.StartsWith(app.Row(7), "row 6");
    }

    [TestMethod]
    public void Item_Without_Content_Is_Refused_And_Can_Be_Replaced()
    {
        var flow = CreateFlow();
        AddRows(flow, 3);
        Layout(flow);

        flow.Items.Insert(1, new DocumentFlowItem { Content = null! });
        Assert.ThrowsExactly<InvalidOperationException>(() => Layout(flow));

        flow.Items[1] = CreateItem(new FlowDocument().Add(new TextBlock(ThreeRows) { Wrap = true }));
        Layout(flow);
        Assert.AreEqual(6, flow.Scroll.ExtentHeight);

        static void Layout(DocumentFlow flow)
        {
            flow.Measure(new LayoutConstraints(0, Width, 0, Height));
            flow.Arrange(new Rectangle(0, 0, Width, Height));
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Random_Changes_Give_The_Same_Screen_As_A_New_Flow(int seed)
    {
        var random = new Random(seed);
        var flow = CreateFlow();
        var texts = new List<List<State<string>>>();
        for (var index = 0; index < 30; index++)
        {
            Insert(index);
        }

        using var app = new LayoutTestApp(flow, Width, Height);
        var log = new List<string>();
        var width = Width;
        for (var step = 0; step < 150; step++)
        {
            for (var count = random.Next(1, 4); count > 0; count--)
            {
                Change();
            }

            app.Settle();

            var expectedFlow = CreateFlow();
            expectedFlow.ItemSpacing = flow.ItemSpacing;
            foreach (var document in texts)
            {
                expectedFlow.Items.Add(CreateItem(CreateDocument([.. document.Select(static text => new State<string>(text.Value))])));
            }

            // Only one app can run on a thread.
            var offset = flow.Scroll.OffsetY;
            var (expectedScreen, expectedExtent) = RunOnThread(() =>
            {
                using var expectedApp = new LayoutTestApp(expectedFlow, width, Height);
                ScrollTo(expectedApp, expectedFlow, offset);
                return (expectedApp.Screen, expectedFlow.Scroll.ExtentHeight);
            });

            var history = string.Join(Environment.NewLine, log.TakeLast(6));
            Assert.AreEqual(expectedExtent, flow.Scroll.ExtentHeight, $"Step {step}: {history}");
            Assert.AreEqual(expectedScreen, app.Screen, $"Step {step}: {history}");
        }

        void Change()
        {
            var index = random.Next(texts.Count);
            var action = texts.Count < 15 ? 0 : random.Next(9);
            log.Add($"{action} at {index}, offset {flow.Scroll.OffsetY}");
            switch (action)
            {
                case 0:
                    Insert(random.Next(texts.Count + 1));
                    break;
                case 1:
                    texts.RemoveAt(index);
                    flow.Items.RemoveAt(index);
                    break;
                case 2:
                    var other = random.Next(texts.Count);
                    (texts[index], texts[other]) = (texts[other], texts[index]);
                    var (item, otherItem) = (flow.Items[index], flow.Items[other]);
                    flow.Items[index] = CreateItem(new FlowDocument());
                    flow.Items[other] = item;
                    flow.Items[index] = otherItem;
                    break;
                case 3:
                    var added = new State<string>(CreateText());
                    texts[index].Add(added);
                    ((FlowDocument)flow.Items[index].Content).Add(CreateBlock(added, texts[index].Count));
                    break;
                case 4:
                    flow.ItemSpacing = random.Next(3);
                    break;
                case 5:
                    width = random.Next(10, 50);
                    app.Resize(width, Height);
                    break;
                case 6:
                    flow.Scroll.SetOffset(0, random.Next(flow.Scroll.ExtentHeight));
                    break;
                default:
                    texts[index][random.Next(texts[index].Count)].Value = CreateText();
                    break;
            }
        }

        void Insert(int index)
        {
            List<State<string>> document = [new(CreateText()), new(CreateText())];
            texts.Insert(index, document);
            flow.Items.Insert(index, CreateItem(CreateDocument(document)));
        }

        string CreateText() => new((char)random.Next('a', 'z' + 1), random.Next(1, 100));

        static FlowDocument CreateDocument(List<State<string>> texts)
        {
            var document = new FlowDocument();
            for (var index = 0; index < texts.Count; index++)
            {
                document.Add(CreateBlock(texts[index], index + 1));
            }

            return document;
        }

        // A block with a visual of its own, or one that shares its visual with others.
        static DocumentFlowBlock CreateBlock(State<string> text, int number)
            => number % 2 == 0 ? new VisualDocumentFlowBlock(new TextBlock(() => text.Value) { Wrap = true }) : new StateBlock(text);
    }

    private static T RunOnThread<T>(Func<T> function)
    {
        T result = default!;
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = function();
            }
            catch (Exception ex)
            {
                exception = ex;
            }
        });
        thread.Start();
        thread.Join();
        return exception is null ? result : throw new AssertFailedException(exception.ToString());
    }

    private static DocumentFlow CreateFlow() => new() { FollowTail = false, ItemSpacing = 0, ItemPadding = Thickness.Zero };

    private static DocumentFlowItem CreateItem(IDocumentFlowContent content) => new() { Content = content };

    private static DocumentFlowItem CreateCountingItem(string text, List<string> measured)
        => CreateItem(new FlowDocument().Add(new CountingVisual(text, measured)));

    private static void AddRows(DocumentFlow flow, int count)
    {
        for (var index = 0; index < count; index++)
        {
            flow.Items.Add(CreateItem(new FlowDocument().AddParagraph($"row {index}")));
        }
    }

    private static void ScrollTo(LayoutTestApp app, DocumentFlow flow, int offset)
    {
        flow.Scroll.SetOffset(0, offset);
        app.Settle();
    }

    /// <summary>
    /// Creates a content of one row, and a change that makes it three rows high.
    /// </summary>
    private static (IDocumentFlowContent Content, Action Change) CreateChange(string kind, DocumentFlow flow, int index)
    {
        var state = new State<string>("x");
        var text = new TextBlock("x") { Wrap = true };
        switch (kind)
        {
            case "text of a visual":
                return (new FlowDocument().Add(text), () => text.Text = ThreeRows);
            case "computed text of a visual":
                return (new FlowDocument().Add(new TextBlock(() => state.Value) { Wrap = true }), () => state.Value = ThreeRows);
            case "text of a child":
                return (new FlowDocument().Add(new Padder(new VStack(text))), () => text.Text = ThreeRows);
            case "added children":
                var stack = new VStack(text);
                return (new FlowDocument().Add(stack), () =>
                {
                    stack.Children.Add(new TextBlock("y"));
                    stack.Children.Add(new TextBlock("z"));
                });
            case "child without a property":
                var slot = new SlotVisual();
                slot.SetChild(text);
                return (new FlowDocument().Add(new VStack(slot)), () => slot.SetChild(new TextBlock(ThreeRows) { Wrap = true }));
            case "update registered later":
                return (new FlowDocument().Add(new VStack(text)), () => text.RegisterDynamicUpdate(static visual => ((TextBlock)visual).Text = ThreeRows));
            case "minimum height":
                return (new FlowDocument().Add(text), () => text.MinHeight = 3);
            case "visibility":
                var details = new TextBlock(new string('y', 45)) { Wrap = true, IsVisible = false };
                return (new FlowDocument().Add(new VStack(text, details)), () => details.IsVisible = true);
            case "style of a visual":
                var styled = new StyledVisual();
                return (new FlowDocument().Add(styled), () => styled.SetStyle(new HeightStyle(3)));
            case "style of a container":
                var container = new VStack(new StyledVisual());
                return (new FlowDocument().Add(new VStack(container)), () => container.SetStyle(new HeightStyle(3)));
            case "style of the flow":
                return (new FlowDocument().Add(new VStack(new StyledVisual())), () => flow.SetStyle(new HeightStyle(3)));
            case "style in a nested flow":
                var innermost = new StyledVisual();
                var styledFlow = CreateFlow();
                styledFlow.Items.Add(CreateItem(new FlowDocument().Add(new VStack(innermost))));
                return (new FlowDocument().Add(new VStack(styledFlow)), () => innermost.SetStyle(new HeightStyle(3)));
            case "computed visual":
                return (new FlowDocument().Add(new ComputedVisual(() => new TextBlock(state.Value) { Wrap = true })), () => state.Value = ThreeRows);
            case "state read by a created visual":
                return (new FlowDocument().Add(new StateBlock(state)), () => state.Value = ThreeRows);
            case "version of a block":
                var block = new KeyedBlock { Text = "x" };
                return (new FlowDocument().Add(block), () => block.Change(ThreeRows, block.Key));
            case "version of a content":
                var content = new TextContent();
                return (content, () => content.Change(ThreeRows));
            case "version of a content with the same block":
                var sameBlockContent = new SameBlockContent();
                return (sameBlockContent, () => sameBlockContent.Change(ThreeRows));
            case "added blocks":
                var document = new FlowDocument().AddParagraph("x");
                return (document, () => document.AddParagraph("y").AddParagraph("z"));
            case "replaced item":
                return (new FlowDocument().AddParagraph("x"), () => flow.Items[index] = CreateItem(new FlowDocument().Add(new TextBlock(ThreeRows) { Wrap = true })));
            case "nested flow":
                var inner = CreateFlow();
                inner.Items.Add(CreateItem(new FlowDocument().Add(text)));
                inner.VerticalScrollEnabled = false;
                return (new FlowDocument().Add(inner), () => text.Text = ThreeRows);
            case "nested markdown":
                var markdown = new MarkdownControl("x");
                return (new FlowDocument().Add(markdown), () => markdown.Markdown = "x\n\ny");
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind.");
        }
    }

    private sealed class CountingVisual(string text, List<string> measured) : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            measured.Add(text);
            return SizeHints.Fixed(new Size(text.Length, 1));
        }

        protected override void RenderOverride(CellBuffer buffer) => buffer.WriteText(Bounds.X, Bounds.Y, text, Style.None);
    }

    private sealed record HeightStyle(int Height) : IStyle<HeightStyle>
    {
        public static HeightStyle Default { get; } = new(1);

        public static StyleKey<HeightStyle> Key { get; } = new(nameof(HeightStyle), Default);
    }

    private sealed class StyledVisual : Visual
    {
        public Action? Detached { get; set; }

        protected override void OnDetachedFromApp(TerminalApp app) => Detached?.Invoke();

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
            => SizeHints.Fixed(new Size(1, GetStyle<HeightStyle>().Height));
    }

    private sealed class AttachedVisual(Action action) : Visual
    {
        protected override void OnAttachedToApp(TerminalApp app) => action();

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(new Size(1, 1));
    }

    private sealed class DetachedVisual(Action<Visual> action) : Visual
    {
        protected override void OnDetachedFromApp(TerminalApp app) => action(this);

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(new Size(1, 1));
    }

    /// <summary>A control that replaces its child without a bindable property.</summary>
    private sealed class SlotVisual : Visual
    {
        private Visual? _child;

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index) => _child!;

        public void SetChild(Visual child)
        {
            if (_child is not null)
            {
                DetachChild(_child);
            }

            _child = child;
            AttachChild(child);
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => _child!.Measure(constraints);

        protected override void ArrangeCore(in Rectangle finalRect) => _child!.Arrange(finalRect);
    }

    /// <summary>A control that builds its child again each time it is measured.</summary>
    private sealed class ReplacingVisual : Visual
    {
        private Visual? _child;

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index) => _child!;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            ReplaceChild(ref _child, new TextBlock("x"));
            return _child!.Measure(constraints);
        }

        protected override void ArrangeCore(in Rectangle finalRect) => _child!.Arrange(finalRect);
    }

    /// <summary>A visual that adds a child of 4 rows on its own when it is laid out.</summary>
    private sealed class GrowingVisual(Func<LayoutConstraints, bool> isMeasuredWithChild, Func<bool> isArrangedWithChild) : Visual
    {
        private Visual? _child;

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index) => _child!;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            if (isMeasuredWithChild(constraints))
            {
                AddChild();
            }

            return _child?.Measure(constraints) ?? SizeHints.Fixed(new Size(1, 1));
        }

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            if (isArrangedWithChild())
            {
                AddChild();
            }

            _child?.Measure(new LayoutConstraints(0, finalRect.Width, 0, LayoutConstants.Infinite));
            _child?.Arrange(finalRect);
        }

        private void AddChild()
        {
            if (_child is null)
            {
                _child = new TextBlock("x") { MinHeight = 4 };
                AttachChild(_child);
            }
        }
    }

    /// <summary>A visual in the first row of a flow, and in the last row of another one, where it is out of the view.</summary>
    private sealed class FlowsWithSameVisual : IDisposable
    {
        private readonly Grid _root;

        public FlowsWithSameVisual(Visual visual, Action<DocumentFlow, DocumentFlow>? configure = null, bool isNested = false)
        {
            OtherFlow = CreateFlow();
            OtherFlow.Items.Add(CreateItem(new FlowDocument().Add(visual)));
            AddRows(OtherFlow, 39);

            Flow = CreateFlow();
            AddRows(Flow, 39);
            var document = new FlowDocument().Add(visual);
            if (isNested)
            {
                var nestedFlow = CreateFlow();
                nestedFlow.Items.Add(CreateItem(document));
                document = new FlowDocument().Add(nestedFlow);
            }

            Flow.Items.Add(CreateItem(document));
            configure?.Invoke(Flow, OtherFlow);

            _root = new Grid { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch }
                .Rows(new RowDefinition { Height = GridLength.Star(1) }, new RowDefinition { Height = GridLength.Star(1) })
                .Columns(new ColumnDefinition { Width = GridLength.Star(1) });
            _root.Cell(OtherFlow, row: 0, column: 0);
            App = new LayoutTestApp(_root, Width, 2 * Height);
            _root.Cell(Flow, row: 1, column: 0);
            App.Settle();
        }

        public DocumentFlow Flow { get; }

        /// <summary>Gets the flow that shows the visual.</summary>
        public DocumentFlow OtherFlow { get; private set; }

        public LayoutTestApp App { get; }

        public void RemoveOtherFlow()
        {
            _root.Cells.RemoveAt(0);
            OtherFlow = null!;
            App.Settle();
        }

        public void Dispose() => App.Dispose();
    }

    private sealed class FactoryBlock(Func<Visual> create, Action<Visual>? release = null) : DocumentFlowBlock
    {
        public override Visual CreateVisual() => create();

        public override void Release(Visual visual)
        {
            if (visual.App is not null)
            {
                release?.Invoke(visual);
            }
        }
    }

    /// <summary>Creates its visuals over a state, for any block of the same kind.</summary>
    private sealed class StateBlock(State<string> text) : DocumentFlowBlock
    {
        public override object? ReuseKey => typeof(StateBlock);

        public override Visual CreateVisual()
        {
            var visual = new TextBlock { Wrap = true };
            TryUpdate(visual);
            return visual;
        }

        public override bool TryUpdate(Visual visual)
        {
            ((TextBlock)visual).Text(() => text.Value);
            return true;
        }
    }

    /// <summary>Uses the same visual as the other blocks of its kind.</summary>
    private sealed class SharedVisualBlock(string text, List<string> updated) : DocumentFlowBlock
    {
        public override object? ReuseKey => typeof(SharedVisualBlock);

        public override Visual CreateVisual()
        {
            var visual = new TextBlock();
            TryUpdate(visual);
            return visual;
        }

        public override bool TryUpdate(Visual visual)
        {
            updated.Add(text);
            ((TextBlock)visual).Text = text;
            return true;
        }
    }

    /// <summary>A block that announces its changes with a bindable version.</summary>
    private sealed class KeyedBlock : DocumentFlowBlock
    {
        private readonly State<int> _version = new(0);
        private readonly Dictionary<Visual, string> _keys = new(ReferenceEqualityComparer.Instance);

        public required string Text { get; set; }

        public string Key { get; set; } = "key";

        public override int Version => _version.Value;

        public override object? ReuseKey => Key;

        public void Change(string text, string key)
        {
            (Text, Key) = (text, key);
            _version.Value++;
        }

        public override Visual CreateVisual()
        {
            var visual = new TextBlock(Text) { Wrap = true };
            _keys.Add(visual, Key);
            return visual;
        }

        public override bool TryUpdate(Visual visual)
        {
            Assert.AreEqual(Key, _keys[visual], "The visual belongs to another key.");
            ((TextBlock)visual).Text = Text;
            return true;
        }
    }

    /// <summary>A content whose version stands for the data of its block.</summary>
    private sealed class SameBlockContent : IDocumentFlowContent
    {
        private readonly State<int> _version = new(0);
        private readonly TextDataBlock _block = new();

        public int Version => _version.Value;

        public int BlockCount => 1;

        public DocumentFlowBlock GetBlock(int index) => _block;

        public void Change(string text)
        {
            _block.Text = text;
            _version.Value++;
        }

        private sealed class TextDataBlock : DocumentFlowBlock
        {
            public string Text { get; set; } = "x";

            public override Visual CreateVisual() => new TextBlock(Text) { Wrap = true };

            public override bool TryUpdate(Visual visual)
            {
                ((TextBlock)visual).Text = Text;
                return true;
            }
        }
    }

    /// <summary>A content that shows another block after a change.</summary>
    private sealed class TextContent : IDocumentFlowContent
    {
        private readonly State<int> _version = new(0);
        private DocumentFlowBlock _block = CreateBlock("x");

        public int Version => _version.Value;

        public int BlockCount => 1;

        public DocumentFlowBlock GetBlock(int index) => _block;

        public void Change(string text)
        {
            _block = CreateBlock(text);
            _version.Value++;
        }

        private static DocumentFlowBlock CreateBlock(string text) => new VisualDocumentFlowBlock(new TextBlock(text) { Wrap = true });
    }
}
