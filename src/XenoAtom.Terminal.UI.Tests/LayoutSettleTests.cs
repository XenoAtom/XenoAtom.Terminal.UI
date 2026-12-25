// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.DataGrid;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Scrolling;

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
    public void VisualMeasuredAgainInArrange_WithTheSameSize_IsArrangedAgain(bool isArrangedBefore)
    {
        var source = new State<int>(3);
        var isChanged = false;
        var measured = 0;
        var arranged = 0;
        var reader = new Bar(
            () =>
            {
                measured = source.Value;
                return new Size(10, 1);
            },
            () => arranged = measured);
        var root = new Host(reader, static (child, constraints) => child.Measure(constraints).Natural, (child, bounds) =>
        {
            if (isArrangedBefore)
            {
                child.Arrange(bounds);
            }

            if (!isChanged)
            {
                isChanged = true;
                source.Value = 7;
                child.Measure(LayoutConstraints.FromMaxSize(new Size(bounds.Width, bounds.Height)));
            }

            if (!isArrangedBefore)
            {
                child.Arrange(bounds);
            }
        });
        using var app = new LayoutTestApp(root, 30, 4);

        Assert.AreEqual(7, arranged);
        Assert.IsLessThanOrEqualTo(2, app.App.LastLayoutPassCount);
    }

    [TestMethod]
    public void VisualMeasuredAgainByAnotherOne_IsArrangedAgain_WhenItsParentIsUpToDate()
    {
        var source = new State<int>(3);
        var next = new State<int>(3);
        var measured = 0;
        var arranged = 0;
        var constraints = LayoutConstraints.FromMaxSize(new Size(10, 1));
        var reader = new Bar(
            () =>
            {
                measured = source.Value;
                return new Size(10, 1);
            },
            () => arranged = measured);
        var parent = new Host(reader, (child, _) => child.Measure(constraints).Natural, static (child, bounds) => child.Arrange(bounds));
        var writer = new ArrangeAction(_ =>
        {
            source.Value = next.Value;
            reader.Measure(constraints);
        });
        using var app = new LayoutTestApp(new VStack(parent, writer), 30, 4);
        Assert.AreEqual(3, arranged);

        next.Value = 7;
        app.Settle();
        Assert.AreEqual(7, arranged);
        Assert.AreEqual(2, app.App.LastLayoutPassCount);
    }

    [TestMethod]
    public void VisualThatArrangeOnlyMeasures_IsNoReasonToRepeatTheLayout()
    {
        var source = new State<int>(0);
        var arrangeCount = 0;
        var sample = new Bar(() =>
        {
            _ = source.Value;
            return new Size(10, 1);
        });
        var constraints = LayoutConstraints.FromMaxSize(new Size(10, 1));
        var root = new Host(sample, (child, _) => child.Measure(constraints).Natural, (child, _) =>
        {
            source.Value = ++arrangeCount;
            child.Measure(constraints);
        });
        using var app = new LayoutTestApp(root, 30, 4);

        Assert.AreEqual(1, arrangeCount);
        Assert.AreEqual(1, app.App.LastLayoutPassCount);
    }

    [TestMethod]
    public void VisualMeasuredAgainAfterAWrite_WithTheSameSize_IsArrangedAgain()
    {
        var source = new State<int>(3);
        var written = new State<int>(3);
        var measured = 0;
        var arranged = 0;
        var writer = new Bar(() => new Size(written.Value = source.Value, 1));

        var reader = new Bar(
            () =>
            {
                measured = written.Value;
                return new Size(10, 1);
            },
            () => arranged = measured);

        // It is measured again because the constraints change. Every size stays the same, so it has no reason to arrange the reader.
        var frame = new Host(reader, static (child, _) => child.Measure(LayoutConstraints.FromMaxSize(new Size(10, 1))).Natural);
        var root = new Host(new VStack(writer, frame), (child, constraints) =>
        {
            child.Measure(new LayoutConstraints(0, 20, 0, constraints.MaxHeight));
            return child.Measure(constraints).Natural;
        });
        using var app = new LayoutTestApp(root, 30, 4);

        source.Value = 7;
        app.Settle();

        Assert.AreEqual(7, arranged);
        Assert.AreEqual(1, app.App.LastLayoutPassCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void VisualMeasuredAgainInArrange_AfterAWrite_StillReachesTheSizeOfItsParent(bool sameConstraints)
    {
        var height = new State<int>(1);
        LayoutConstraints measured = default;
        var parent = new Host(
            new Bar(() => new Size(5, height.Value)),
            (child, constraints) => child.Measure(measured = constraints).Natural,
            (child, rect) => child.Measure(sameConstraints ? measured : new LayoutConstraints(0, rect.Width, 0, 10)));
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
        var next = 1;
        var host = new Host(bar, (child, constraints) =>
        {
            var size = child.Measure(constraints).Natural;
            width.Value = next = 3 - next;
            return size;
        });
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
    public void ListFilledFromASequenceThatFails_IsShownWithItsNewItems()
    {
        var list = new BindableList<string>();
        using var app = new LayoutTestApp(new TextBlock(() => $"{list.Count} items"), 30, 4);

        Assert.Throws<OperationCanceledException>(() => list.AddRange(GetItems()));
        app.Settle();

        Assert.AreEqual("1 items", app.Row(0));

        static IEnumerable<string> GetItems()
        {
            yield return "first";
            throw new OperationCanceledException();
        }
    }

    [TestMethod]
    public void ListThatAnUpdateFailsToFill_IsNoChange()
    {
        var list = new BindableList<string>();
        var runs = 0;
        var label = new TextBlock().Update(label =>
        {
            runs++;
            if (list.Count == 0)
            {
                Assert.Throws<OperationCanceledException>(() => list.AddRange(GetItems()));
            }
        });
        using var app = new LayoutTestApp(label, 30, 4);

        Assert.AreEqual(1, runs);

        static IEnumerable<string> GetItems()
        {
            yield return GetItem();
        }

        static string GetItem() => throw new OperationCanceledException();
    }

    [TestMethod]
    [DataRow("nothing")]
    [DataRow("failure")]
    [DataRow("refused")]
    public void ListThatReceivesNothing_KeepsItsVersion(string kind)
    {
        var list = new BindableList<string>(new object(), "Items", onAdding: _ => throw new OperationCanceledException());
        using var app = new LayoutTestApp(new TextBlock(() => $"version {list.Version}"), 30, 4);
        var version = list.Version;

        switch (kind)
        {
            case "nothing":
                list.AddRange(Enumerable.Range(0, 0).Select(static i => $"{i}"));
                break;
            case "failure":
                Assert.Throws<OperationCanceledException>(() => list.AddRange(Enumerable.Range(0, 1).Select(GetItem)));
                break;
            case "refused":
                Assert.Throws<OperationCanceledException>(() => list.Add("item"));
                Assert.Throws<OperationCanceledException>(() => list.Insert(0, "item"));
                break;
        }

        app.Settle();
        Assert.AreEqual(version, list.Version);
        Assert.AreEqual($"version {version}", app.Row(0));

        static string GetItem(int index) => throw new OperationCanceledException();
    }

    [TestMethod]
    public void ListThatRefusesAnIndex_StaysAsItWas()
    {
        var text = new TextBlock("new");
        var stack = new VStack(new TextBlock("first"), new TextBlock("second"));
        using var app = new LayoutTestApp(stack, 30, 4);
        var version = stack.Children.Version;

        Assert.Throws<ArgumentOutOfRangeException>(() => stack.Children.Move(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.Children.Move(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.Children.Move(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.Children.Insert(3, text));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.Children.Insert(-1, text));

        app.Settle();
        Assert.HasCount(2, stack.Children);
        Assert.AreEqual(version, stack.Children.Version);
        Assert.IsNull(text.Parent);
        Assert.AreEqual("first", app.Row(0));
        Assert.AreEqual("second", app.Row(1));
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
        var count = -1;
        var host = new Host(child, (visual, constraints) =>
        {
            count = items.Count;
            return visual.Measure(constraints).Natural;
        });
        using var app = new LayoutTestApp(new VStack(host), 30, 4);

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void ParentsThatMeasureTheirChildTwice_AroundAWrite_UseTheNewSize()
    {
        var first = CreateWidthThenHeightHost(new State<int>(2), 8);
        var second = CreateWidthThenHeightHost(new State<int>(2), 8);
        using var app = new LayoutTestApp(new VStack(first, second).HorizontalAlignment(Align.Start), 40, 4);

        Assert.AreEqual(8, first.DesiredSize.Width);
        Assert.AreEqual(8, second.DesiredSize.Width);
    }

    [TestMethod]
    public void ParentThatMeasuresItsChildTwice_AroundSeveralWrites_UsesTheLastSize()
    {
        var host = CreateWidthThenHeightHost(new State<int>(2), 4, 6, 8);
        using var app = new LayoutTestApp(new VStack(host), 40, 4);

        Assert.AreEqual(8, host.DesiredSize.Width);
    }

    [TestMethod]
    public void ParentThatAlwaysChangesItsChildBetweenTwoMeasures_Settles()
    {
        // It asks for both sizes each time, so to run again gives the same.
        var wide = new State<bool>(false);
        var host = new Host(new Bar(() => new Size(wide.Value ? 8 : 2, 1)), (child, constraints) =>
        {
            wide.Value = false;
            var narrow = child.Measure(constraints).Natural.Width;
            wide.Value = true;
            return new Size(narrow + child.Measure(constraints).Natural.Width, 1);
        });
        using var app = new LayoutTestApp(new VStack(host), 40, 4);

        Assert.AreEqual(10, host.DesiredSize.Width);
        Assert.IsLessThanOrEqualTo(2, app.App.LastLayoutPassCount);
    }

    [TestMethod]
    public void ValueReadOnlyUnderTheFirstConstraints_IsStillADependency()
    {
        var width = new State<int>(2);
        var written = false;
        var host = new Host(new Bar(constraints => new Size(constraints.MaxWidth > 20 ? width.Value : 1, 1)), (child, constraints) =>
        {
            var narrow = new LayoutConstraints(0, 20, 0, constraints.MaxHeight);
            var ideal = child.Measure(constraints).Natural.Width;
            child.Measure(narrow);
            if (!written)
            {
                written = true;
                width.Value = 8;
            }

            return new Size(ideal, child.Measure(narrow).Natural.Height);
        });
        using var app = new LayoutTestApp(host, 40, 4);
        Assert.AreEqual(8, host.DesiredSize.Width);

        width.Value = 12;
        app.Settle();

        Assert.AreEqual(12, host.DesiredSize.Width);
    }

    [TestMethod]
    public void SizeChangedInArrange_WhenTheMeasureOfTheParentWasCached_ReachesTheParent()
    {
        var width = new State<int>(2);
        var isWide = new State<bool>(false);
        LayoutConstraints measured = default;
        var host = new Host(
            new Bar(() => new Size(width.Value, 1)),
            (child, constraints) => child.Measure(measured = constraints).Natural,
            (child, _) =>
            {
                if (isWide.Value)
                {
                    width.Value = 8;
                }

                child.Measure(measured);
            });
        using var app = new LayoutTestApp(new VStack(host), 40, 4);

        isWide.Value = true;
        app.Settle();

        Assert.AreEqual(8, host.DesiredSize.Width);
    }

    [TestMethod]
    public void WriteBeforeTheFirstMeasureOfAPass_DoesNotHideOneAfterIt()
    {
        var width = new State<int>(2);
        var isWide = new State<bool>(false);
        var written = false;
        var host = new Host(new Bar(() => new Size(width.Value, 1)), (child, constraints) =>
        {
            var write = isWide.Value && !written;
            if (write)
            {
                width.Value = 4;
            }

            var ideal = child.Measure(constraints).Natural.Width;
            if (write)
            {
                written = true;
                width.Value = 8;
            }

            return new Size(ideal, child.Measure(constraints).Natural.Height);
        });
        using var app = new LayoutTestApp(new VStack(host), 40, 4);

        isWide.Value = true;
        app.Settle();

        Assert.AreEqual(8, host.DesiredSize.Width);
    }

    [TestMethod]
    [DataRow(9)]
    [DataRow(16)]
    public void SizeThatNeedsMoreThanOneLayout_IsReachedInTheNextFrame(int lastWidth)
    {
        var width = new State<int>(1);
        var next = 1;
        var host = new Host(new Bar(() => new Size(width.Value, 1)), (child, constraints) =>
        {
            var size = child.Measure(constraints).Natural;
            if (next < lastWidth)
            {
                width.Value = ++next;
            }

            return size;
        });
        using var app = new LayoutTestApp(new VStack(host), 40, 4);

        Assert.AreEqual(lastWidth, host.DesiredSize.Width);
    }

    [TestMethod]
    public void LayoutThatDidNotSettle_LeavesTheNextChangeAllItsPasses()
    {
        var changed = new LayoutTrigger(new State<int>(0), "Changed");
        var width = 1;
        var lastWidth = 100;
        var visual = new Bar(
            () =>
            {
                changed.Track();
                return new Size(width, 1);
            },
            () =>
            {
                if (width < lastWidth)
                {
                    width++;
                    changed.Raise();
                }
            });
        using var app = new LayoutTestApp(new VStack(visual), 40, 4);

        lastWidth = width + 9;
        changed.Raise();
        app.Settle();

        Assert.AreEqual(lastWidth, visual.DesiredSize.Width);
    }

    [TestMethod]
    public void TriggerRaisedByThePhaseThatTracksIt_RepeatsThePhaseUntilNothingChanges()
    {
        var changed = new LayoutTrigger(new State<int>(0), "Changed");
        var width = 1;
        var visual = new Bar(() =>
        {
            changed.Track();
            var result = new Size(width, 1);
            if (width < 4)
            {
                width++;
                changed.Raise();
            }

            return result;
        });
        using var app = new LayoutTestApp(new VStack(visual), 40, 4);

        Assert.AreEqual(4, visual.DesiredSize.Width);
    }

    [TestMethod]
    public void VisualMovedToAnotherApp_RepeatsItsFirstLayoutThere()
    {
        var items = new BindableList<int>();
        var visual = new Bar(() =>
        {
            var result = new Size(1 + items.Count, 1);
            if (items.Count == 0)
            {
                items.Add(1);
            }

            return result;
        });
        var root = new VStack(visual);
        using (new LayoutTestApp(root))
        {
            Assert.AreEqual(2, visual.DesiredSize.Width);
        }

        root.Children.Clear();
        items.Clear();
        using var app = new LayoutTestApp(new VStack(visual));

        Assert.AreEqual(2, visual.DesiredSize.Width);
    }

    [TestMethod]
    public void UpdateThatNeverSettles_LeavesTheAppIdle()
    {
        var items = new BindableList<int> { 0 };
        var text = new TextBlock("text");
        text.Update(_ => items[0] = 1 - items[0]);
        using var app = new LayoutTestApp(new VStack(text), 30, 4);

        Assert.AreEqual("text", app.Row(0));
        Assert.IsFalse(app.Tick());
    }

    [TestMethod]
    public void ChildrenAttachedAgainByEveryPreparation_LeaveTheAppIdle()
    {
        var panel = new RebuildingPanel();
        using var app = new LayoutTestApp(new VStack(panel), 30, 4);

        Assert.AreEqual("row", app.Row(0));
        Assert.IsFalse(app.Tick());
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

    public static IEnumerable<object[]> ScrollableControls()
    {
        const int Count = 50;
        string[] rows = Enumerable.Range(0, Count).Select(static i => $"row {i:000}").ToArray();
        yield return Row("ListBox", () => new ListBox<string>(rows));
        yield return Row("OptionList", () => new OptionList<string>(rows));
        yield return Row("RadioButtonList", () => new RadioButtonList<string>(rows));
        yield return Row("SelectionList", () => new SelectionList<string>(rows));
        yield return Row("TreeView", () => new TreeView(rows.Select(static text => new TreeNode(new TextBlock(text)))));
        yield return Row("DataGrid", () => new DataGridControl { Document = CreateDocument(Count) });
        yield return Row("TextArea", () => new TextArea(string.Join('\n', rows)));
        yield return Row("CodeEditor", () => new CodeEditor(string.Join('\n', rows)));

        static object[] Row(string name, Func<Visual> create) => [name, create];
    }

    [TestMethod]
    [DynamicData(nameof(ScrollableControls))]
    public void ScrollStep_IsShownInOnePass_WithoutMeasuring(string name, Func<Visual> create)
    {
        var content = create();
        var scroll = ((IScrollable)content).Scroll;
        var viewer = new ScrollViewer(content);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{scroll.OffsetY}"), viewer), 30, 12);
        app.App.IsFrameDiagnosticsEnabled = true;
        app.Tick();

        for (var offset = 1; offset <= 12; offset += 5)
        {
            var before = app.Screen;
            scroll.SetOffset(0, offset);
            Assert.IsTrue(app.Tick(), name);
            var measures = app.App.DebugOverlayMetrics!.Measure.Calls;
            Assert.IsFalse(app.Tick(), name);
            Assert.AreEqual(1, app.App.LastLayoutPassCount, name);
            Assert.AreEqual(offset, scroll.OffsetY, name);
            Assert.AreEqual(offset, viewer.VerticalOffset, name);
            Assert.AreEqual($"{offset}", app.Row(0), name);
            Assert.AreNotEqual(before, app.Screen, name);

            // Only the label, whose text has changed, and its parents.
            Assert.IsLessThanOrEqualTo(6, measures, name);
        }
    }

    [TestMethod]
    public void OffsetBeyondTheEnd_IsBroughtIntoRangeInOnePass()
    {
        var viewer = new ScrollViewer(new VStack(Enumerable.Range(0, 50).Select(static i => (Visual)new TextBlock($"row {i:000}")).ToArray()));
        using var app = new LayoutTestApp(viewer, 30, 8);

        viewer.VerticalOffset = int.MaxValue;

        Assert.AreEqual(1, app.Settle());
        Assert.AreEqual(1, app.App.LastLayoutPassCount);
        Assert.AreEqual(42, viewer.VerticalOffset);
        Assert.StartsWith("row 049", app.Row(7));
    }

    [TestMethod]
    public void OffsetBeyondTheEnd_OfAScrollableContent_IsBroughtIntoRange()
    {
        var list = new ListBox<string>(Enumerable.Range(0, 50).Select(static i => $"row {i:000}"));
        var viewer = new ScrollViewer(list);
        using var app = new LayoutTestApp(viewer, 30, 8);
        list.Scroll.SetOffset(0, 42);
        app.Settle();

        // The scroll model is at its end already, so only the offset of the viewer has to change back.
        viewer.VerticalOffset = 1000;
        app.Settle();

        Assert.AreEqual(42, viewer.VerticalOffset);
        Assert.AreEqual(42, list.Scroll.OffsetY);
    }

    [TestMethod]
    public void LogLineAppendedAtTheTail_IsShownInOnePass()
    {
        var log = new LogControl();
        for (var i = 0; i < 50; i++)
        {
            log.AppendLine($"line {i:000}");
        }

        using var app = new LayoutTestApp(log, 30, 8);

        log.AppendLine("appended");

        Assert.AreEqual(1, app.Settle());
        Assert.AreEqual(1, app.App.LastLayoutPassCount);
        Assert.Contains("appended", app.Screen);
    }

    [TestMethod]
    public void SelectionWrittenByAnUpdate_DoesNotMakeTheUpdateDependOnTheScroll()
    {
        var selected = new State<int>(0);
        var runs = 0;
        var list = new ListBox<string>(Enumerable.Range(0, 50).Select(static i => $"row {i:000}"));
        list.Update(l =>
        {
            runs++;
            l.SelectedIndex = selected.Value;
        });
        using var app = new LayoutTestApp(new ScrollViewer(list), 30, 8);
        selected.Value = 20;
        app.Settle();
        Assert.IsGreaterThan(0, list.Scroll.OffsetY);
        var before = runs;

        list.Scroll.ScrollBy(0, 5);
        app.Settle();

        Assert.AreEqual(before, runs);
        Assert.AreEqual(20, list.SelectedIndex);
    }

    [TestMethod]
    [DataRow("editor")]
    [DataRow("log")]
    [DataRow("flow")]
    [DataRow("flow item")]
    public void ContentChangedByAnUpdate_DoesNotMakeTheUpdateDependOnTheScroll(string control)
    {
        var count = new State<int>(50);
        var runs = 0;
        var editor = new TextArea();
        var log = new LogControl { MaxCapacity = 50, FollowTail = false };
        var flow = new DocumentFlow { MaxCapacity = 50, FollowTail = false };
        (Visual Content, Action<int> Change, Action<int> Scroll) tested = control switch
        {
            "editor" => (editor, n => editor.Text = string.Join('\n', Enumerable.Range(0, n)), offset => editor.Scroll.SetOffset(0, offset)),
            "log" => (log, n => log.AppendLine($"line {n}"), ScrollTo(log)),
            "flow" => (flow, AddItem, ScrollTo(flow)),
            _ => (flow, n => { AddItem(n); flow.ScrollToItem(n % 40); }, ScrollTo(flow)),
        };
        var (content, change, scroll) = tested;
        for (var i = 0; i < 50; i++)
        {
            log.AppendLine($"line {i}");
            AddItem(i);
        }

        content.Update(_ =>
        {
            runs++;
            change(count.Value);
        });
        using var app = new LayoutTestApp(content, 30, 8);
        scroll(20);
        app.Settle();
        var beforeChange = runs;

        count.Value++;
        app.Settle();
        Assert.AreEqual(beforeChange + 1, runs);

        scroll(10);
        app.Settle();
        Assert.AreEqual(beforeChange + 1, runs);

        void AddItem(int n) => flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().AddParagraph($"item {n}") });

        static Action<int> ScrollTo(Visual visual)
            => offset => visual.EnumerateVisualsDepthFirst().OfType<ScrollViewer>().First().VerticalOffset = offset;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FilterOfAGrid_IsShownByAnotherGridOfTheSameView(bool otherFirst)
    {
        using var view = new DataGridDocumentView(CreateDocument(50));
        var grid = new DataGridControl { View = view, FilterRowVisible = true };
        var other = new DataGridControl { View = view };
        using var app = new LayoutTestApp(otherFirst ? new HStack(other, grid) : new HStack(grid, other), 60, 12);
        Assert.AreEqual(50, other.Scroll.ExtentHeight);

        grid.EnumerateVisualsDepthFirst().OfType<TextBox>().First().Text = "row 04";
        app.Settle();

        Assert.AreEqual(10, grid.Scroll.ExtentHeight);
        Assert.AreEqual(10, other.Scroll.ExtentHeight);
        Assert.Contains("row 040", app.Row(1));
    }

    [TestMethod]
    public void HandlerOfAViewFilteredByAGrid_CanChangeAnything()
    {
        using var view = new DataGridDocumentView(CreateDocument(50));
        var grid = new DataGridControl { View = view, FilterRowVisible = true };
        var changes = new State<int>(0);
        view.Changed += (_, _) => changes.Value++;
        using var app = new LayoutTestApp(new DockLayout().Content(grid).Bottom(new TextBlock(() => $"changes={changes.Value}")), 60, 12);
        var before = changes.Value;

        grid.EnumerateVisualsDepthFirst().OfType<TextBox>().First().Text = "row 04";
        app.Settle();

        Assert.AreEqual(before + 1, changes.Value);
        Assert.AreEqual($"changes={before + 1}", app.Row(11));
        Assert.AreEqual(10, grid.Scroll.ExtentHeight);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ViewFilteredInTheLayoutOfAGrid_KeepsItsFilter(bool isTakenFromTheGrid)
    {
        using var view = new DataGridDocumentView(CreateDocument(50));
        var grid = new DataGridControl { View = view, FilterRowVisible = true };
        using (BindingManager.Current.StartTracking())
        {
            // The grid applies its empty filter row after the layout.
            grid.Measure(new Size(20, 7));
            if (isTakenFromTheGrid)
            {
                grid.View = null;
            }

            view.SetFilters([new DataGridFilterDescription("value", "row 04")]);
        }

        Assert.AreEqual(10, view.CurrentSnapshot.RowCount);
    }

    [TestMethod]
    public void FilterTypedInTheLayoutOfAGrid_ReplacesTheOneThatWaits()
    {
        using var view = new DataGridDocumentView(CreateDocument(50));
        var changes = 0;
        view.Changed += (_, _) => changes++;
        var grid = new DataGridControl { View = view, FilterRowVisible = true };
        var root = new VStack();
        using var app = new LayoutTestApp(root, 60, 12);
        using (BindingManager.Current.StartTracking())
        {
            // The grid applies the filter of its row after the layout: first the empty one, then this one.
            grid.Measure(new Size(20, 7));
            grid.EnumerateVisualsDepthFirst().OfType<TextBox>().First().Text = "row 04";
            root.Children.Add(grid);
            grid.Measure(new Size(20, 7));
        }

        app.Settle();

        Assert.AreEqual(10, view.CurrentSnapshot.RowCount);
        Assert.AreEqual(10, grid.Scroll.ExtentHeight);
        Assert.AreEqual(1, changes);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BlockMeasuredByAScrollToItsItem_StillFollowsItsText(bool computed)
    {
        var text = new State<string>("before");
        var block = new TextBlock("original");
        var flow = new DocumentFlow { FollowTail = false };
        flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().Add(block) });
        using var app = new LayoutTestApp(flow, 32, 8);
        if (computed)
        {
            block.Text(() => text.Value);
        }
        else
        {
            block.Update(target => target.Text = text.Value);
        }

        flow.ItemSpacing++;
        flow.ScrollToItem(0);
        app.Settle();
        Assert.Contains("before", app.Screen);

        text.Value = "after";
        app.Settle();
        Assert.Contains("after", app.Screen);
    }

    private static DataGridListDocument<State<string>> CreateDocument(int count)
    {
        var document = new DataGridListDocument<State<string>>();
        document.AddColumn(new DataGridColumnInfo<string>("value", "Value", false, State<string>.Accessor.Value));
        for (var i = 0; i < count; i++)
        {
            document.AddRow(new State<string>($"row {i:000}"));
        }

        return document;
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

    [TestMethod]
    public void DocumentFlowBlock_WithAnotherHeightOnceAttached_IsMeasuredWithIt()
    {
        // The flow is measured with one width and arranged with another. The new block ends up as high as the old one was.
        var flow = new DocumentFlow { ItemPadding = Thickness.Zero, ItemSpacing = 0, FollowTail = false };
        flow.Items.Add(CreateItem(detachedHeight: 3));
        using var app = new LayoutTestApp(
            new Host(flow, static (child, constraints) => child.Measure(constraints).Natural) { ArrangedChildWidth = 20 },
            40,
            9);
        Assert.AreEqual(3, flow.DesiredSize.Height);

        flow.Items[0] = CreateItem(detachedHeight: 1);
        app.Settle();

        Assert.AreEqual(3, flow.Scroll.ExtentHeight);
        Assert.AreEqual(3, flow.DesiredSize.Height);

        static DocumentFlowItem CreateItem(int detachedHeight)
        {
            Bar? bar = null;
            bar = new Bar(() => new Size(3, bar!.Parent is null ? detachedHeight : 3));
            return new DocumentFlowItem { Content = new FlowDocument().Add(bar), Padding = Thickness.Zero, Alignment = DocumentFlowAlignment.Stretch };
        }
    }

    /// <summary>
    /// Creates a visual that asks its child for a width, changes that width to the next of the given values, then measures the child
    /// under a narrower constraint for its height.
    /// </summary>
    private static Host CreateWidthThenHeightHost(State<int> width, params int[] nextWidths)
    {
        var next = 0;
        return new Host(new Bar(() => new Size(width.Value, 1)), (child, constraints) =>
        {
            var ideal = child.Measure(constraints).Natural.Width;
            if (next < nextWidths.Length)
            {
                width.Value = nextWidths[next++];
            }

            return new Size(ideal, child.Measure(new LayoutConstraints(0, 20, 0, constraints.MaxHeight)).Natural.Height);
        });
    }

    /// <summary>A visual with a computed size, drawn with '#'.</summary>
    private sealed class Bar(Func<LayoutConstraints, Size> size, Action? arrange = null) : Visual
    {
        public Bar(Func<Size> size, Action? arrange = null) : this(_ => size(), arrange)
        {
        }

        public int MeasureCount { get; private set; }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            MeasureCount++;
            return SizeHints.Fixed(size(constraints));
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

    /// <summary>Hosts a child that it measures and arranges with the given functions.</summary>
    private sealed class Host : Visual
    {
        private readonly Visual _child;
        private readonly Func<Visual, LayoutConstraints, Size> _measure;
        private readonly Action<Visual, Rectangle>? _arrange;

        public Host(Visual child, Func<Visual, LayoutConstraints, Size> measure, Action<Visual, Rectangle>? arrange = null)
        {
            _child = child;
            _measure = measure;
            _arrange = arrange;
            AttachChild(child);
        }

        public int MeasureCount { get; private set; }

        public int? ArrangedChildWidth { get; init; }

        protected override int ChildrenCount => 1;

        protected override Visual GetChild(int index) => _child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            MeasureCount++;
            return SizeHints.Fixed(_measure(_child, constraints));
        }

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            _arrange?.Invoke(_child, finalRect);
            _child.Arrange(finalRect with { Width = ArrangedChildWidth ?? finalRect.Width });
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

    /// <summary>Removes its text block and adds it again in PrepareChildren.</summary>
    private sealed class RebuildingPanel : Panel
    {
        private readonly TextBlock _text = new("row");

        protected override void PrepareChildren()
        {
            if (Children.Count > 0)
            {
                Children.Clear();
            }

            Children.Add(_text);
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => _text.Measure(constraints);

        protected override void ArrangeCore(in Rectangle finalRect) => _text.Arrange(finalRect);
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
