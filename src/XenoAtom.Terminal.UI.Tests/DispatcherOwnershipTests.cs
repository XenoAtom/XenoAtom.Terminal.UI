// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Scrolling;
using XenoAtom.Terminal.UI.Threading;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class DispatcherOwnershipTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void State_Ownership_Follows_The_App_Run_Not_The_Thread(bool readInNextApp)
    {
        TestThreads.Run(() =>
        {
            using var terminal = new TerminalInstance(new InMemoryTerminalBackend(new TerminalSize(30, 5)));
            var state = new State<int>(1);
            var first = CreateApp(new TextBlock(() => $"First {state.Value}"), terminal);
            first.BeginRun();
            try
            {
                first.Tick();
            }
            finally
            {
                first.EndRun();
                first.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }

            var next = CreateApp(
                readInNextApp ? new TextBlock(() => $"Next {state.Value}") : new TextBlock("Unrelated"),
                terminal);
            next.BeginRun();
            try
            {
                next.Tick();
                TestThreads.Run(() =>
                {
                    if (readInNextApp)
                    {
                        Assert.IsFalse(state.CheckAccess());
                        Assert.AreSame(next.Dispatcher, state.Dispatcher);
                        Assert.Throws<InvalidOperationException>(() => state.Value = 2);
                    }
                    else
                    {
                        Assert.IsTrue(state.CheckAccess(), "An unrelated app must not retain the previous app's state ownership.");
                        Assert.AreSame(Dispatcher.Current, state.Dispatcher);
                        state.Value = 2;
                        Assert.AreEqual(2, state.Value);
                    }
                });
            }
            finally
            {
                next.EndRun();
                next.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [TestMethod]
    public void State_Cannot_Acquire_An_Owner_While_Another_Run_Owns_It()
    {
        var state = new State<int>(1);
        using var host = AppThread.Start(() =>
        {
            var terminal = new TerminalInstance(new InMemoryTerminalBackend(new TerminalSize(30, 5)));
            return CreateApp(new TextBlock(() => $"Owned {state.Value}"), terminal);
        });

        TestThreads.Run(() =>
        {
            using var terminal = new TerminalInstance(new InMemoryTerminalBackend(new TerminalSize(30, 5)));
            var app = CreateApp(new TextBlock("Other"), terminal);
            app.BeginRun();
            try
            {
                // A tracked read can race another app's first read between checking access and acquiring ownership.
                Assert.Throws<InvalidOperationException>(() => state.TryAcquireDispatcher(Dispatcher.Current));
                Assert.AreSame(host.App.Dispatcher, state.Dispatcher);
            }
            finally
            {
                app.EndRun();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [TestMethod]
    public void Rejected_Second_App_Does_Not_Change_The_Running_Apps_Terminal()
    {
        TestThreads.Run(() =>
        {
            using var terminal = new TerminalInstance(new InMemoryTerminalBackend(new TerminalSize(30, 5)));
            var first = CreateApp(new TextBlock("First"), terminal);
            var second = CreateApp(new TextBlock("Second"), terminal);
            first.BeginRun();
            try
            {
                first.Tick();
                var markupStyles = terminal.MarkupStyles;
                var synchronizationContext = SynchronizationContext.Current;

                Assert.Throws<InvalidOperationException>(second.BeginRun);

                Assert.AreSame(markupStyles, terminal.MarkupStyles);
                Assert.AreSame(first, Dispatcher.Current.AttachedApp);
                Assert.AreSame(synchronizationContext, SynchronizationContext.Current);
                Assert.AreSame(terminal, Terminal.Instance);
                first.Tick();
            }
            finally
            {
                first.EndRun();
                first.DisposeAsync().AsTask().GetAwaiter().GetResult();
                second.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [TestMethod]
    public void UnattachedElement_ReadByAnApp_BelongsToItsThread()
    {
        var control = new TextBlock("before");
        var unread = new TextBlock("before");
        var task = new ProgressTask("task");
        using (new LayoutTestApp(new TextBlock(() => $"{control.Text} {task.Value}")))
        {
            TestThreads.Run(() =>
            {
                unread.Text = "after";
                Assert.Throws<InvalidOperationException>(() => control.Text = "after");
                Assert.Throws<InvalidOperationException>(() => task.Value = 1);
            });

            Assert.AreEqual("before", control.Text);
            Assert.AreEqual(0, task.Value);
        }

        TestThreads.Run(() =>
        {
            control.Text = "after";
            task.Value = 1;
        });
        Assert.AreEqual("after", control.Text);
        Assert.AreEqual(1, task.Value);
    }

    [TestMethod]
    public void RemovedElement_ReadByAnotherVisual_StillBelongsToTheApp()
    {
        var control = new TextBlock("before");
        var bar = new BarChartItem("bar", 1);
        var chart = new BarChart { Items = { bar } };
        var host = new VStack(control, chart);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{control.Text} {bar.Value}"), host));

        host.Children.Remove(control);
        chart.Items.Remove(bar);
        app.Settle();

        TestThreads.Run(() =>
        {
            Assert.Throws<InvalidOperationException>(() => control.Text = "after");
            Assert.Throws<InvalidOperationException>(() => bar.Value = 2);
        });
    }

    [TestMethod]
    public void RemovedElement_ReadByItsContainerOnly_CanMoveToAnAppOnAnotherThread()
    {
        var control = new TextBlock("moved");
        var bar = new BarChartItem("bar", 1);
        var chart = new BarChart { Items = { bar } };
        var panel = new VStack(control, chart);
        var host = new VStack(panel);
        using var app = new LayoutTestApp(host);

        host.Children.Remove(panel);
        app.Settle();

        TestThreads.Run(() =>
        {
            using var next = new LayoutTestApp(panel);
            control.Text = "changed";
            bar.Value = 2;
            next.Settle();
            Assert.AreEqual("changed", next.Row(0));
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemovedElement_CanMoveToAnAppOnAnotherThread_WithWhatDependsOnIt(bool readerFirst)
    {
        var control = new TextBlock("moved");
        var bar = new BarChartItem("bar", 1);
        var chart = new BarChart { Items = { bar } };
        var label = new TextBlock(() => $"{control.Text} {bar.Value}");
        var panel = readerFirst ? new VStack(label, control, chart) : new VStack(control, chart, label);
        var host = new VStack(panel);
        using var app = new LayoutTestApp(host);

        host.Children.Remove(panel);
        app.Settle();

        TestThreads.Run(() =>
        {
            using var next = new LayoutTestApp(panel);
            control.Text = "changed";
            bar.Value = 2;
            next.Settle();
            Assert.Contains("changed 2", next.Screen);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemovedElement_IsFree_OnceNothingDependsOnIt(bool isReaderRemoved)
    {
        var control = new TextBlock("before");
        var bar = new BarChartItem("bar", 1);
        var isRead = new State<bool>(true);
        var label = new TextBlock(() => isRead.Value ? $"{control.Text} {bar.Value}" : "none");
        var host = new VStack(label, control);
        using var app = new LayoutTestApp(host);
        host.Children.Remove(control);
        app.Settle();
        TestThreads.Run(() =>
        {
            Assert.Throws<InvalidOperationException>(() => control.Text = "after");
            Assert.Throws<InvalidOperationException>(() => bar.Value = 2);
        });

        if (isReaderRemoved)
        {
            host.Children.Remove(label);
        }
        else
        {
            isRead.Value = false;
        }

        app.Settle();

        TestThreads.Run(() =>
        {
            control.Text = "after";
            bar.Value = 2;
        });
        Assert.AreEqual("after", control.Text);
        Assert.AreEqual(2, bar.Value);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemovedElement_ReadByAnUpdateThatGoesOn_StillBelongsToTheApp(bool isAttached)
    {
        // The update takes the place of the only visual that depends on the source.
        var source = new TextBlock("before");
        var host = new VStack(new TextBlock(() => source.Text!));
        if (isAttached)
        {
            host.Children.Add(source);
        }

        var isStarted = new State<bool>(false);
        var isChanged = false;
        var label = new TextBlock("none").Update(visual =>
        {
            if (!isStarted.Value)
            {
                return;
            }

            visual.Text = source.Text;
            if (!isChanged)
            {
                isChanged = true;
                host.Children.Clear();
                TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => source.Text = "after"));
            }
        });
        using var app = new LayoutTestApp(new VStack(label, host));

        isStarted.Value = true;
        app.Settle();

        Assert.IsTrue(isChanged);
        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => source.Text = "after"));
        source.Text = "after";
        app.Settle();
        Assert.AreEqual("after", app.Row(0));
    }

    [TestMethod]
    public void ElementReadByAnUpdateThatRemovesItsVisual_IsFree()
    {
        var source = new TextBlock("before");
        var host = new VStack();
        host.Children.Add(new TextBlock("label").Update(label =>
        {
            _ = source.Text;
            host.Children.Remove(label);
        }));
        using var app = new LayoutTestApp(host);
        Assert.IsEmpty(host.Children);

        TestThreads.Run(() => source.Text = "after");

        Assert.AreEqual("after", source.Text);
    }

    [TestMethod]
    public void RemovedElement_WithAPartThatHasMoved_IsFree()
    {
        var node = new TreeNode("child");
        var first = new TreeView { Roots = { new TreeNode("first") { IsExpanded = true, Children = { node } } } };
        var second = new TreeView { Roots = { new TreeNode("second") { IsExpanded = true } } };
        var host = new VStack(first, second);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{node.IsExpanded}"), host));
        first.Roots[0].Children.Remove(node);
        second.Roots[0].Children.Add(node);
        app.Settle();

        host.Children.Clear();
        app.Settle();

        TestThreads.Run(() =>
        {
            Assert.Throws<InvalidOperationException>(() => new LayoutTestApp(second));
            using var next = new LayoutTestApp(first);
            Assert.Contains("first", next.Screen);
        });
    }

    [TestMethod]
    public void RemovedElement_TakenDuringARunThatDoesNotReadIt_IsFree()
    {
        var control = new TextBlock("before");
        var host = new VStack(control);
        var isStarted = new State<bool>(false);
        var label = new TextBlock("none").Update(visual =>
        {
            if (isStarted.Value)
            {
                TestThreads.Run(() => control.Text = "after");
                visual.Text = "done";
            }
        });
        using var app = new LayoutTestApp(new VStack(label, host));
        host.Children.Remove(control);
        app.Settle();

        isStarted.Value = true;
        app.Settle();

        Assert.AreEqual("done", app.Row(0));
        Assert.AreEqual("after", control.Text);
    }

    [TestMethod]
    public void RemovedElement_WhosePartIsReadOnAnotherThread_StaysWithTheRunThatReadsIt()
    {
        var source = new TextBlock("before");
        var scroll = new ScrollModel(source);
        var isChecked = false;
        using var app = new LayoutTestApp(new TextBlock("none").Update(visual =>
        {
            visual.Text = source.Text;
            if (!isChecked)
            {
                isChecked = true;
                TestThreads.Run(() =>
                {
                    using (BindingManager.Current.StartTracking())
                    {
                        Assert.Throws<InvalidOperationException>(() => scroll.OffsetY);
                    }

                    Assert.Throws<InvalidOperationException>(() => source.Text = "after");
                });
            }
        }));

        Assert.IsTrue(isChecked);
        Assert.AreEqual("before", app.Row(0));
    }

    [TestMethod]
    public void RemovedElement_TakenDuringARunWithTheSameHistory_IsFree()
    {
        // Two threads that have tracked the same number of scopes.
        TestThreads.Run(() =>
        {
            var control = new TextBlock("control");
            var scroll = new ScrollModel(control);
            var host = new VStack(control);
            using var app = new LayoutTestApp(host);
            host.Children.Clear();
            app.Settle();
            using var unrelated = BindingManager.Current.StartTracking();

            TestThreads.Run(() =>
            {
                var otherHost = new VStack(new TextBlock("control"));
                using var other = new LayoutTestApp(otherHost);
                otherHost.Children.Clear();
                other.Settle();
                using var run = BindingManager.Current.StartTracking();
                _ = scroll.OffsetY;
                control.Text = "changed";
            });
        });
    }

    [TestMethod]
    public void ElementAttachedAgain_WhileAnotherThreadAsksForIt_BelongsToTheApp()
    {
        var control = new TextBlock("control");
        var host = new VStack(control);
        using var app = new LayoutTestApp(host);
        using var isStarted = new ManualResetEventSlim();
        var isDone = false;
        var worker = new Thread(() =>
        {
            isStarted.Set();
            while (!Volatile.Read(ref isDone))
            {
                control.CheckAccess();
            }
        }) { IsBackground = true };
        worker.Start();
        isStarted.Wait();

        var lost = 0;
        try
        {
            for (var i = 0; i < 50_000; i++)
            {
                host.Children.Clear();
                host.Children.Add(control);
                Thread.SpinWait(20);
                lost += control.OwnerDispatcher is null ? 1 : 0;
            }
        }
        finally
        {
            Volatile.Write(ref isDone, true);
            worker.Join();
        }

        Assert.AreEqual(0, lost);
    }

    [TestMethod]
    public void TwoApps_ThatExchangeElements_DoNotBlockEachOther()
    {
        const int rounds = 2000;
        var offered = new (TextBlock Control, ScrollModel Scroll)[2];
        using var barrier = new Barrier(2);
        TestThreads.RunConcurrently(2, index =>
        {
            var control = new TextBlock("moved");
            var own = (Control: control, Scroll: new ScrollModel(control));
            var node = new TreeNode("node");
            var host = new VStack();
            try
            {
                // The app follows a node, so that it has to look for the control that holds it.
                using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{node.IsExpanded}"), new TreeView { Roots = { node } }, host));
                for (var i = 0; i < rounds; i++)
                {
                    host.Children.Add(own.Control);
                    Assert.AreSame(app.App.Dispatcher, own.Control.OwnerDispatcher);
                    host.Children.Remove(own.Control);
                    offered[index] = own;

                    // Both apps read the element of the other one at the same time, and so ask for it.
                    Assert.IsTrue(barrier.SignalAndWait(TestThreads.Timeout));
                    own = offered[1 - index];
                    using (BindingManager.Current.StartTracking())
                    {
                        _ = own.Scroll.OffsetY;
                    }

                    if (i % 100 == 0)
                    {
                        app.Settle();
                    }

                    Assert.IsTrue(barrier.SignalAndWait(TestThreads.Timeout));
                }
            }
            catch
            {
                barrier.RemoveParticipant();
                throw;
            }
        });
    }

    [TestMethod]
    public void RemovedElements_TakenByAnotherThread_DoNotEachLookAtAllThatIsRead()
    {
        const int count = 200;
        var control = new TextBlock("control");
        var parts = Enumerable.Range(0, count).Select(_ => new CountedPart(control)).ToArray();
        var host = new VStack();
        using var app = new LayoutTestApp(new VStack(control, host, new TextBlock(() => $"{parts.Sum(part => part.Read())}")));
        var moved = Enumerable.Range(0, count).Select(i => new TextBlock($"{i}")).ToArray();
        foreach (var visual in moved)
        {
            host.Children.Add(visual);
        }

        host.Children.Clear();
        app.Settle();
        foreach (var part in parts)
        {
            part.Lookups = 0;
        }

        TestThreads.Run(() =>
        {
            foreach (var visual in moved)
            {
                visual.Text = "moved";
            }
        });

        Assert.IsLessThanOrEqualTo(2 * count, parts.Sum(part => part.Lookups));
    }

    [TestMethod]
    public void RemovedElements_TakenOneByOne_DoNotEachLookAtAllThatIsRead()
    {
        const int count = 100;
        var control = new TextBlock("control");
        var parts = Enumerable.Range(0, count).Select(_ => new CountedPart(control)).ToArray();
        var moved = Enumerable.Range(0, count).Select(static i => new TextBlock($"{i}")).ToArray();
        var host = new VStack(moved);
        using var app = new LayoutTestApp(new VStack(control, host, new TextBlock(() => $"{parts.Sum(static part => part.Read())}")));
        foreach (var part in parts)
        {
            part.Lookups = 0;
        }

        foreach (var visual in moved)
        {
            host.Children.Remove(visual);
            TestThreads.Run(() => visual.Text = "moved");
        }

        Assert.IsLessThanOrEqualTo(2 * count, parts.Sum(static part => part.Lookups));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemovedElement_ThatHasReceivedAPartOfAnUnfinishedRange_StillBelongsToTheApp(bool isInterrupted)
    {
        var item = new MenuItem("item");
        var first = new MenuBar { Items = { item } };
        var second = new MenuBar();
        var free = new TextBlock("free");
        var host = new VStack(first, second, free);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{item.IsEnabled}"), host));
        host.Children.Clear();
        app.Settle();
        first.Items.Remove(item);
        TestThreads.Run(() => free.Text = "taken");

        var isFree = true;
        if (isInterrupted)
        {
            Assert.Throws<OperationCanceledException>(() => second.Items.AddRange(GetItems()));
        }
        else
        {
            second.Items.AddRange(GetItems());
        }

        Assert.IsFalse(isFree);
        TestThreads.Run(() => Assert.IsFalse(second.CheckAccess()));

        IEnumerable<MenuItem> GetItems()
        {
            yield return item;
            TestThreads.Run(() => isFree = second.CheckAccess());
            if (isInterrupted)
            {
                throw new OperationCanceledException();
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemovedElement_ReadByAHiddenBlock_StillBelongsToTheApp(bool isReaderFirst)
    {
        var source = new TextBlock("source") { MinHeight = 1 };
        var reader = new TextBlock("reader").MinHeight(() => source.MinHeight);
        var flow = CreateFlow(isReaderFirst ? [reader, source] : [source, reader]);
        using var app = new LayoutTestApp(flow, 30, 6);
        flow.Scroll.SetOffset(0, 12);
        app.Settle();

        flow.Items.RemoveAt(isReaderFirst ? 1 : 0);
        app.Settle();
        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => source.MinHeight = 4));

        source.MinHeight = 4;
        app.Settle();
        Assert.AreEqual(20 + 4, flow.Scroll.ExtentHeight);

        flow.Items.RemoveAt(0);
        app.Settle();
        TestThreads.Run(() => source.MinHeight = 5);
    }

    [TestMethod]
    public void ElementReadByAHiddenBlock_BelongsToTheAppFromTheFirstRead()
    {
        var source = new TextBlock("source") { MinHeight = 1 };
        var isMeasured = false;
        var checks = 0;
        var reader = new TextBlock("reader").MinHeight(() =>
        {
            var height = source.MinHeight;
            if (isMeasured)
            {
                checks++;
                TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => source.MinHeight = 4));
            }

            return height;
        });
        var flow = CreateFlow([.. Enumerable.Range(0, 20).Select(static i => new TextBlock($"row {i}")), reader]);

        isMeasured = true;
        using var app = new LayoutTestApp(flow, 30, 6);

        Assert.AreNotEqual(0, checks);
        Assert.AreEqual(1, source.MinHeight);
    }

    [TestMethod]
    public void RemovedElement_ThatReceivesAPartAfterAnotherWasTaken_StillBelongsToTheApp()
    {
        // What the first check has found out about the nodes must not be used for the second one.
        var node = new TreeNode("node");
        var first = new TreeView { Roots = { node } };
        var second = new TreeView();
        var free = new TextBlock("free");
        var host = new VStack(first, second, free);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{node.IsExpanded}"), host));
        host.Children.Clear();
        app.Settle();
        TestThreads.Run(() => free.Text = "taken");

        using (BindingManager.Current.SuppressWriteTracking())
        {
            first.Roots.Remove(node);
            second.Roots.Add(node);
        }

        TestThreads.Run(() =>
        {
            Assert.IsFalse(second.CheckAccess());
            Assert.IsTrue(first.CheckAccess());
        });
    }

    [TestMethod]
    [DataRow("new tree", false)]
    [DataRow("new tree", true)]
    [DataRow("tree that was free", false)]
    [DataRow("tree that was free", true)]
    public void ElementOutOfTheApp_ThatReceivesAPartReadByTheApp_BelongsToTheApp(string kind, bool isNested)
    {
        var node = new TreeNode("node");
        var first = new TreeView { Roots = { node } };
        var second = new TreeView();
        var host = new VStack(first, second);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{node.IsExpanded}"), host));
        host.Children.Clear();
        app.Settle();
        if (kind == "new tree")
        {
            second = new TreeView();
        }
        else
        {
            TestThreads.Run(() => Assert.IsTrue(second.CheckAccess()));
        }

        first.Roots.Remove(node);
        second.Roots.Add(isNested ? new TreeNode("parent") { Children = { node } } : node);

        TestThreads.Run(() =>
        {
            Assert.IsFalse(second.CheckAccess());
            Assert.IsTrue(first.CheckAccess());
        });

        second.Roots.Clear();
        TestThreads.Run(() => Assert.IsTrue(second.CheckAccess()));
    }

    [TestMethod]
    public void PartReadByAnApp_ThatAnElementOfAnotherAppRefuses_StaysWhereItWas()
    {
        var menu = new MenuItem("menu");
        var item = new MenuItem("item");
        using var app = new LayoutTestApp(new MenuBar { Items = { menu } });

        TestThreads.Run(() =>
        {
            using var otherApp = new LayoutTestApp(new TextBlock(() => $"{item.IsEnabled}"));
            Assert.Throws<InvalidOperationException>(() => menu.Items.Add(item));
            Assert.IsEmpty(menu.Items);

            item.IsEnabled = false;
            otherApp.Settle();
            Assert.AreEqual("False", otherApp.Row(0));
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ItemsOfAMenuInAnApp_AreChangedByTheThreadOfTheAppOnly(bool isSubmenu)
    {
        var item = new MenuItem("item") { Items = { new MenuItem("first") } };
        var menu = isSubmenu ? new MenuItem("menu") { Items = { item } } : item;
        var bar = new MenuBar { Items = { menu } };
        var root = new VStack(new TextBlock(() => $"{item.Items.Count}"), bar);
        using var app = new LayoutTestApp(root);

        TestThreads.Run(() =>
        {
            Assert.Throws<InvalidOperationException>(() => item.Items.Add(new MenuItem("second")));
            Assert.Throws<InvalidOperationException>(() => item.Items.AddRange(new MenuItem("second"), new MenuItem("third")));
            Assert.Throws<InvalidOperationException>(() => item.Items.RemoveAt(0));
            Assert.Throws<InvalidOperationException>(() => item.Items.Clear());
        });
        Assert.HasCount(1, item.Items);

        item.Items.Add(new MenuItem("second"));
        app.Settle();
        Assert.AreEqual("2", app.Row(0));
    }

    [TestMethod]
    public void ChildrenOfANodeInAnApp_AreChangedByTheThreadOfTheAppOnly()
    {
        var node = new TreeNode("node");
        using var app = new LayoutTestApp(new TreeView { Roots = { new TreeNode("root") { Children = { node } } } });

        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => node.Children.Add(new TreeNode("child"))));
        Assert.IsEmpty(node.Children);
    }

    [TestMethod]
    public void ChildrenOfANode_AreChangedByTheThreadOfTheAppOnly_WhileTheNodeEntersTheApp()
    {
        var header = new AttachedVisual();
        var node = new TreeNode(header);
        var tree = new TreeView();
        var isAttached = false;
        header.Attached = () =>
        {
            isAttached = true;
            TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => node.Children.Add(new TreeNode("child"))));
        };
        using var app = new LayoutTestApp(tree);

        tree.Roots.Add(node);

        Assert.IsTrue(isAttached);
        Assert.IsEmpty(node.Children);
    }

    [TestMethod]
    public void ItemsReadByTheApp_AreChangedByItsThreadOnly_WhenItDoesNotShowThemAnyMore()
    {
        var item = new MenuItem("item");
        var node = new TreeNode("node");
        var host = new VStack(new MenuBar { Items = { item } }, new TreeView { Roots = { node } });
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{item.Items.Count} {node.Children.Count}"), host));
        host.Children.Clear();
        app.Settle();

        TestThreads.Run(() =>
        {
            var child = new TreeNode("child");
            Assert.Throws<InvalidOperationException>(() => node.Children.Add(child));
            Assert.IsNull(child.Parent);
            Assert.Throws<InvalidOperationException>(() => item.Items.Add(new MenuItem("child")));
        });
        Assert.IsEmpty(item.Items);
        Assert.IsEmpty(node.Children);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ObjectWithAListOfParts_IsNotKeptForThem(bool isRefused)
    {
        var node = new TreeNode("node");
        var state = new State<int>(0);
        using var app = new LayoutTestApp(new TextBlock(() => $"{node.IsExpanded}"));
        var list = new BindableList<TreeNode>(state, "Nodes", onAdding: _ =>
        {
            if (isRefused)
            {
                throw new OperationCanceledException();
            }
        });

        if (isRefused)
        {
            Assert.Throws<OperationCanceledException>(() => list.Add(node));
        }
        else
        {
            list.Add(node);
        }

        TestThreads.Run(() => Assert.IsTrue(state.CheckAccess()));
    }

    [TestMethod]
    public void PartReadByTheApp_CanBeInAListOfAnyObject()
    {
        var node = new TreeNode("node");
        using var app = new LayoutTestApp(new TextBlock(() => $"{node.IsExpanded}"));
        var added = 0;
        var list = new BindableList<TreeNode>(new object(), "Nodes", onAdding: _ => added++) { node };

        Assert.HasCount(1, list);
        Assert.AreEqual(1, added);
    }

    [TestMethod]
    public void DeepTree_BuiltWhileTheAppReadsAPart_DoesNotLookAtAllNodesAboveEachOne()
    {
        const int depth = 20_000;
        const int maxAttempts = 5;
        var node = new TreeNode("node");
        using var app = new LayoutTestApp(new TextBlock(() => $"{node.IsExpanded}"));

        // Looking at the 200 million pairs of nodes takes more than a second, and adding the nodes a few milliseconds. The machine can
        // be busy with other tests: one fast attempt is enough.
        var fastest = double.MaxValue;
        for (var attempt = 0; attempt < maxAttempts && fastest >= 200; attempt++)
        {
            var nodes = Enumerable.Range(0, depth).Select(static _ => new TreeNode("node")).ToArray();
            var start = Stopwatch.GetTimestamp();
            for (var i = 1; i < depth; i++)
            {
                nodes[i - 1].Children.Add(nodes[i]);
            }

            fastest = Math.Min(fastest, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        Assert.IsLessThan(200, fastest);
    }

    [TestMethod]
    public void RemovedElement_ThatIsFree_HasTheDispatcherOfTheCallingThread()
    {
        var control = new TextBlock("control");
        var read = new TextBlock("read");
        var host = new VStack(control, read);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => read.Text!), host));
        var dispatcher = app.App.Dispatcher;
        host.Children.Clear();
        app.Settle();

        TestThreads.Run(() =>
        {
            Assert.AreSame(dispatcher, read.Dispatcher);
            Assert.AreSame(Dispatcher.Current, control.Dispatcher);
        });
    }

    [TestMethod]
    public void RemovingElements_ThatDependOnOthers_DoesNotLookAtAllOfThem()
    {
        const int count = 2000;
        var sources = Enumerable.Range(0, count).Select(i => new TextBlock($"{i}")).ToArray();
        var rows = new VStack();
        foreach (var source in sources)
        {
            rows.Children.Add(new TextBlock(() => source.Text!));
        }

        using var app = new LayoutTestApp(rows);
        var before = GC.GetAllocatedBytesForCurrentThread();
        rows.Children.Clear();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsLessThan(500L * count, allocated);
        app.Settle();
        TestThreads.Run(() =>
        {
            foreach (var source in sources)
            {
                source.Text = "after";
            }
        });
    }

    [TestMethod]
    [DataRow("scroll model")]
    [DataRow("node")]
    public void PartOfAnElementOfAnApp_CannotBeReadByAnother(string part)
    {
        var owner = new TextBlock("owner");
        var scroll = new ScrollModel(owner);
        var node = new TreeNode("node");
        using var app = new LayoutTestApp(new VStack(owner, new TreeView { Roots = { node } }));

        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(
            () => new LayoutTestApp(new TextBlock(() => part == "node" ? $"{node.IsExpanded}" : $"{scroll.OffsetY}"))));
    }

    [TestMethod]
    public void RemovedElement_WithAPartReadBeforeItWasPlaced_StillBelongsToTheApp()
    {
        var node = new TreeNode("node");
        var host = new VStack();
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{node.IsExpanded}"), host));
        var tree = new TreeView { Roots = { node } };
        host.Children.Add(tree);
        app.Settle();
        host.Children.Remove(tree);
        app.Settle();

        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => new LayoutTestApp(tree)));
    }

    [TestMethod]
    [DataRow("node")]
    [DataRow("menu item")]
    public void RemovedElement_WithAPartReadByAnotherVisual_StillBelongsToTheApp(string part)
    {
        var node = new TreeNode("child");
        var item = new MenuItem("item");
        Visual control = part == "node"
            ? new TreeView { Roots = { new TreeNode("parent") { IsExpanded = true, Children = { node } } } }
            : new MenuBar { Items = { new MenuItem("menu") { Items = { item } } } };
        var host = new VStack(control);
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{node.IsExpanded} {item.IsEnabled}"), host));

        host.Children.Remove(control);
        app.Settle();

        TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => new LayoutTestApp(control)));
    }

    [TestMethod]
    public void RemovedMenu_ThatWasOpen_CanMoveToAnAppOnAnotherThread()
    {
        var bar = new MenuBar { Items = { new MenuItem("menu") { Items = { new MenuItem("sub") { Items = { new MenuItem("item") } } } } } };
        var host = new VStack(bar);
        using var app = new LayoutTestApp(host);
        bar.OpenMenu();
        app.Settle();
        Assert.Contains("sub", app.Screen);
        app.SendKey(TerminalKey.Right);
        Assert.Contains("item", app.Screen);
        app.SendKey(TerminalKey.Escape);
        app.SendKey(TerminalKey.Escape);
        Assert.DoesNotContain("sub", app.Screen);

        host.Children.Remove(bar);
        app.Settle();

        TestThreads.Run(() =>
        {
            using var next = new LayoutTestApp(bar);
            Assert.Contains("menu", next.Row(0));
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ElementReadByAnApp_CannotBeAttachedToAnother(bool insideAPanel)
    {
        var control = new TextBlock("before");
        Visual moved = insideAPanel ? new VStack(control) : control;
        using var app = new LayoutTestApp(new TextBlock(() => control.Text!));

        TestThreads.Run(() =>
        {
            var host = new VStack();
            using var next = new LayoutTestApp(host);

            Assert.Throws<InvalidOperationException>(() => host.Children.Add(moved));

            Assert.IsEmpty(host.Children);
            Assert.IsNull(moved.Parent);
            Assert.IsNull(control.App);
            Assert.IsFalse(control.CheckAccess());
        });

        control.Text = "after";
        app.Settle();
        Assert.AreEqual("after", app.Row(0));
    }

    [TestMethod]
    public void ElementReadByAnApp_CannotBeTheRootOfAnother()
    {
        var control = new TextBlock("before");
        var panel = new VStack(control);
        using var app = new LayoutTestApp(new TextBlock(() => control.Text!));

        TestThreads.Run(() =>
        {
            using var terminal = new TerminalInstance(new InMemoryTerminalBackend(new TerminalSize(30, 5)));
            var next = CreateApp(panel, terminal);
            Assert.Throws<InvalidOperationException>(next.BeginRun);
            Assert.IsNull(control.App);
            Assert.IsNull(Dispatcher.Current.AttachedApp);
            Assert.IsFalse(control.CheckAccess());
        });
    }

    [TestMethod]
    public void ItemReadByAnApp_CannotBeAddedToAListOnAnotherThread()
    {
        var bar = new BarChartItem("bar", 1);
        using var app = new LayoutTestApp(new TextBlock(() => $"{bar.Value}"));

        TestThreads.Run(() =>
        {
            var chart = new BarChart();
            Assert.Throws<InvalidOperationException>(() => chart.Items.Add(bar));
            Assert.IsEmpty(chart.Items);
        });
    }

    [TestMethod]
    public void ListChangedOnAnotherThread_IsLeftAsItWas()
    {
        var visual = new VStack(new TextBlock("first"), new TextBlock("second"));
        using var app = new LayoutTestApp(visual);
        var version = visual.Children.Version;

        TestThreads.Run(() =>
        {
            Assert.Throws<InvalidOperationException>(() => visual.Children.Add(new TextBlock("third")));
            Assert.Throws<InvalidOperationException>(() => visual.Children.AddRange(new TextBlock("third")));
            Assert.Throws<InvalidOperationException>(() => visual.Children.Insert(0, new TextBlock("third")));
            Assert.Throws<InvalidOperationException>(() => visual.Children[0] = new TextBlock("third"));
            Assert.Throws<InvalidOperationException>(() => visual.Children.RemoveAt(0));
            Assert.Throws<InvalidOperationException>(() => visual.Children.RemoveRange(0, 1));
            Assert.Throws<InvalidOperationException>(() => visual.Children.Move(0, 1));
            Assert.Throws<InvalidOperationException>(visual.Children.Clear);
        });

        Assert.AreEqual(version, visual.Children.Version);
        Assert.HasCount(2, visual.Children);
        Assert.AreEqual("first", app.Row(0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SourceOfAnAttachedElement_ChangedOnAnotherThread_IsLeftAsItWas(bool suppressed)
    {
        var source = new TextBlock("before");
        var target = new TextBlock(((TextBlock.IBindings)source).Text);
        using var app = new LayoutTestApp(target);

        TestThreads.Run(() =>
        {
            using var suppression = suppressed ? BindingManager.Current.SuppressWriteTracking() : default;
            Assert.Throws<InvalidOperationException>(() => source.Text = "after");
        });
        Assert.AreEqual("before", source.Text);

        source.Text = "after";
        app.Settle();
        Assert.AreEqual("after", app.Row(0));
    }

    /// <summary>Creates a flow of the visuals, with 20 rows of text after them.</summary>
    private static DocumentFlow CreateFlow(IEnumerable<Visual> visuals)
    {
        var flow = new DocumentFlow { FollowTail = false, ItemSpacing = 0, ItemPadding = Thickness.Zero };
        foreach (var visual in visuals.Concat(Enumerable.Range(0, 20).Select(static i => new TextBlock($"row {i}"))))
        {
            flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().Add(visual) });
        }

        return flow;
    }

    private sealed class CountedPart(Visual owner) : IVisualElement, ITrackedElement
    {
        private static readonly BindingAccessor<int> ReadAccessor = new(nameof(Read), static _ => 0, setter: null);

        public int Lookups { get; set; }

        public TerminalApp? App => owner.App;

        CreationScope ITrackedElement.CreatedIn => default;

        ITrackedElement? ITrackedElement.Container
        {
            get
            {
                Lookups++;
                return owner;
            }
        }

        public int Read()
        {
            BindingManager.Current.RegisterRead(this, ReadAccessor);
            return 0;
        }
    }

    private static TerminalApp CreateApp(Visual root, TerminalInstance terminal) => new(root, terminal, new TerminalAppOptions
    {
        HostKind = TerminalHostKind.Fullscreen,
        EnableMouse = false,
        EnableBracketedPaste = false,
    });

    private sealed class AttachedVisual : Visual
    {
        public Action? Attached { get; set; }

        protected override void OnAttachedToApp(TerminalApp app) => Attached?.Invoke();

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(new Size(1, 1));
    }
}
