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
