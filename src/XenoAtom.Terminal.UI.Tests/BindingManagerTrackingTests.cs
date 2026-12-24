// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests what a tracked run may read and write.
/// </summary>
[TestClass]
public sealed class BindingManagerTrackingTests
{
    [TestMethod]
    public void ReadThenWrite_InOneRun_Throws()
    {
        var state = new State<int>(0);
        using var session = BindingManager.Current.StartTracking();
        _ = state.Value;

        var exception = Assert.Throws<InvalidOperationException>(() => state.Value = 1);

        Assert.Contains("State`1.Value", exception.Message);
        Assert.AreEqual(0, state.Value);
    }

    [TestMethod]
    public void WriteAfterReadInAnOuterRun_WithoutTheLoopCheck_MakesTheOuterRunOutOfDate()
    {
        var manager = BindingManager.Current;
        var state = new State<int>(0);
        manager.EnableDependencyLoopCheck = false;
        try
        {
            using var outer = manager.StartTracking("outer");
            _ = state.Value;
            var beforeWrite = manager.Clock;
            using (manager.StartTracking("inner"))
            {
                state.Value = 1;
            }

            Assert.AreEqual(beforeWrite, manager.GetRunStamp());
        }
        finally
        {
            manager.EnableDependencyLoopCheck = true;
        }
    }

    [TestMethod]
    public void RefusedWrite_CanBeRepeatedAfterTheRun()
    {
        var source = new State<string?>("before");
        var target = new Controls.TextBlock(source);
        using (BindingManager.Current.StartTracking())
        {
            _ = source.Value;
            Assert.Throws<InvalidOperationException>(() => source.Value = "after");
        }

        source.Value = "after";

        Assert.AreEqual("after", target.Text);
    }

    [TestMethod]
    public void ReadThenWrite_OfTheSameValue_IsNotAWrite()
    {
        var state = new State<int>(5);
        using var session = BindingManager.Current.StartTracking();
        _ = state.Value;

        state.Value = 5;

        Assert.IsEmpty(session.Writes);
    }

    [TestMethod]
    public void WriteThenRead_InOneRun_DoesNotDependOnTheValue()
    {
        var state = new State<int>(0);
        using var session = BindingManager.Current.StartTracking();
        state.Value = 1;

        Assert.AreEqual(1, state.Value);

        Assert.Contains((Binding)state, session.Writes);
        Assert.DoesNotContain((Binding)state, session.Reads);
    }

    [TestMethod]
    public void Write_OfAValueReadByAnOuterRun_Throws()
    {
        var state = new State<int>(0);
        using var outer = BindingManager.Current.StartTracking("outer");
        _ = state.Value;
        using var inner = BindingManager.Current.StartTracking("inner");

        var exception = Assert.Throws<InvalidOperationException>(() => state.Value = 1);

        Assert.Contains("State`1.Value", exception.Message);
        Assert.Contains("outer", exception.Message);
        Assert.AreEqual(0, state.Value);
    }

    [TestMethod]
    public void Write_OfAValueReadByAnEndedRun_IsAccepted()
    {
        var state = new State<int>(0);
        using var outer = BindingManager.Current.StartTracking("outer");
        using (BindingManager.Current.StartTracking("first"))
        {
            _ = state.Value;
        }

        using (BindingManager.Current.StartTracking("second"))
        {
            state.Value = 1;
        }

        Assert.AreEqual(1, state.Value);
    }
}
