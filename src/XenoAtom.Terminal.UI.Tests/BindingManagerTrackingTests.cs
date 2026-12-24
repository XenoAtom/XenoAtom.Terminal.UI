// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;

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

        Assert.Contains("State<Int32>.Value", exception.Message);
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
    public void ReadThenWrite_OfAPropertyThatAllowsIt_NeedsAnotherRead()
    {
        var manager = BindingManager.Current;
        var (value, other) = (new CorrectedValue(), new CorrectedValue());
        using var outer = manager.StartTracking("outer");
        _ = value.Value;
        var beforeWrite = manager.Clock;
        using (var inner = manager.StartTracking("inner"))
        {
            _ = value.Value;
            _ = other.Value;

            value.Value = 1;
            Assert.AreEqual(beforeWrite, manager.GetRunStamp());
            _ = other.Value;
            Assert.AreEqual(beforeWrite, manager.GetRunStamp());

            Assert.AreEqual(1, value.Value);
            Assert.AreEqual(manager.Clock, manager.GetRunStamp());
            Assert.Contains(new Binding(value, CorrectedValue.Accessor), inner.Reads);
        }

        // The outer run still goes by the old value.
        Assert.AreEqual(beforeWrite, manager.GetRunStamp());
        _ = value.Value;
        Assert.AreEqual(manager.Clock, manager.GetRunStamp());
    }

    [TestMethod]
    public void WriteThenRead_OfAPropertyThatAllowsReadThenWrite_IsADependency()
    {
        var value = new CorrectedValue();
        using var session = BindingManager.Current.StartTracking();

        value.Value = 1;
        _ = value.Value;

        Assert.Contains(new Binding(value, CorrectedValue.Accessor), session.Reads);
    }

    [TestMethod]
    public void Peek_IsNoDependency()
    {
        var state = new State<int>(1);
        var target = new TextBlock("text");
        using var session = BindingManager.Current.StartTracking();

        Assert.AreEqual(1, state.Peek());
        Assert.AreEqual("text", ((TextBlock.IBindings)target).Text.Peek());

        Assert.IsEmpty(session.Reads);
        state.Value = 2;
        Assert.AreEqual(2, state.Peek());
    }

    [TestMethod]
    public void RefusedWrite_CanBeRepeatedAfterTheRun()
    {
        var source = new State<string?>("before");
        var target = new TextBlock(source);
        using (BindingManager.Current.StartTracking())
        {
            _ = source.Value;
            Assert.Throws<InvalidOperationException>(() => source.Value = "after");
        }

        source.Value = "after";

        Assert.AreEqual("after", target.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteOfTheSourceOfAValueReadBefore_IsRefusedAsAWhole(bool throughTheTarget)
    {
        var source = new State<string?>("before");
        var target = new TextBlock(source);
        using var app = new LayoutTestApp(target);
        using (BindingManager.Current.StartTracking())
        {
            _ = target.Text;

            var exception = Assert.Throws<InvalidOperationException>(() => Write("after"));

            Assert.Contains("TextBlock.Text", exception.Message);
        }

        Assert.AreEqual("before", source.Value);
        Assert.AreEqual("before", target.Text);

        Write("after");
        app.Settle();
        Assert.AreEqual("after", target.Text);
        Assert.AreEqual("after", app.Row(0));

        void Write(string value)
        {
            if (throughTheTarget)
            {
                target.Text = value;
            }
            else
            {
                source.Value = value;
            }
        }
    }

    [TestMethod]
    public void WriteOfAnUnattachedSourceOfAValueReadBefore_IsRefusedAsAWhole()
    {
        var source = new TextBlock("before");
        var target = new TextBlock(((TextBlock.IBindings)source).Text);
        using var app = new LayoutTestApp(target);
        using (BindingManager.Current.StartTracking())
        {
            _ = target.Text;
            Assert.Throws<InvalidOperationException>(() => source.Text = "after");
        }

        Assert.AreEqual("before", source.Text);
        Assert.AreEqual("before", target.Text);

        source.Text = "after";
        app.Settle();
        Assert.AreEqual("after", app.Row(0));
    }

    [TestMethod]
    public void WriteOfTheSourceOfTheSourceOfAValueReadBefore_IsRefusedAsAWhole()
    {
        var source = new State<string?>("before");
        var middle = new TextBlock(source);
        var target = new TextBlock(((TextBlock.IBindings)middle).Text);
        using var app = new LayoutTestApp(new VStack(middle, target));
        using (BindingManager.Current.StartTracking())
        {
            _ = target.Text;
            Assert.Throws<InvalidOperationException>(() => source.Value = "after");
        }

        Assert.AreEqual("before", source.Value);
        Assert.AreEqual("before", middle.Text);
    }

    [TestMethod]
    public void NotificationOfASource_MakesTheRunThatReadTheTargetOutOfDate()
    {
        // The source has changed already, so its target follows whatever has read it.
        var source = new NotifyingSource();
        var target = new TextBlock(new Binding<string?>(source, NotifyingSource.Accessor));
        using var app = new LayoutTestApp(target);
        var manager = BindingManager.Current;
        using var session = manager.StartTracking();
        _ = target.Text;
        var beforeWrite = manager.Clock;

        source.Set("after");

        Assert.AreEqual("after", target.Text);
        Assert.IsLessThanOrEqualTo(beforeWrite + 1, manager.GetRunStamp());
        Assert.IsGreaterThan(manager.GetRunStamp(), manager.Clock);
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

        Assert.Contains("State<Int32>.Value", exception.Message);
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

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteOfTheFirstOfManyBoundValues_IsRefusedAsAWhole(bool onAnotherThread)
    {
        var chain = Enumerable.Range(0, 40).Select(static _ => new State<int>(0)).ToArray();
        for (var i = 1; i < chain.Length; i++)
        {
            chain[i].BindValue(chain[i - 1]);
        }

        using var app = new LayoutTestApp(new TextBlock(() => $"{chain[^1].Value}"));
        if (onAnotherThread)
        {
            TestThreads.Run(() => Assert.Throws<InvalidOperationException>(() => chain[0].Value = 1));
        }
        else
        {
            using var session = BindingManager.Current.StartTracking();
            _ = chain[^1].Value;
            Assert.Throws<InvalidOperationException>(() => chain[0].Value = 1);
        }

        Assert.IsTrue(chain.All(static state => state.Value == 0));
    }

    [TestMethod]
    public void WriteOfAValueBoundInACircle_EndsAtTheFirstOne()
    {
        var (first, second) = (new State<int>(0), new State<int>(0));
        second.BindValue(first);
        BindingManager.Current.RegisterBoundValue(first, State<int>.Accessor.Value, second, static (_, _) => { });

        first.Value = 1;

        Assert.AreEqual(1, second.Value);
    }

    [TestMethod]
    public void ScopeOpenedUnderSuppression_TracksItsOwnReads()
    {
        // As when a command, which its caller does not want to depend on, measures a visual.
        var manager = BindingManager.Current;
        var state = new State<int>(0);
        using var outer = manager.StartTracking("outer");
        using (manager.SuppressReadTracking())
        {
            using (var inner = manager.StartTracking("inner"))
            {
                _ = state.Value;
                Assert.Contains((Binding)state, inner.Reads);
            }

            _ = state.Value;
        }

        Assert.IsEmpty(outer.Reads);
        _ = state.Value;
        Assert.Contains((Binding)state, outer.Reads);
    }

    [TestMethod]
    public void SuppressionsOfNestedScopes_CanEndInAnyOrder()
    {
        var manager = BindingManager.Current;
        var state = new State<int>(0);
        using var outer = manager.StartTracking("outer");
        var outerSuppression = manager.SuppressReadTracking();
        using (var inner = manager.StartTracking("inner"))
        {
            using (manager.SuppressReadTracking())
            {
                outerSuppression.Dispose();
                _ = state.Value;
                Assert.IsEmpty(inner.Reads);
            }

            _ = state.Value;
            Assert.Contains((Binding)state, inner.Reads);
        }

        Assert.IsEmpty(outer.Reads);
        _ = state.Value;
        Assert.Contains((Binding)state, outer.Reads);
    }

    [TestMethod]
    public void SuppressionThatEndsAfterItsScope_DoesNotConcernTheNextOne()
    {
        var manager = BindingManager.Current;
        var state = new State<int>(0);
        BindingManager.SuppressReadTrackingSession late;
        using (manager.StartTracking("first"))
        {
            late = manager.SuppressReadTracking();
        }

        using var next = manager.StartTracking("next");
        using (manager.SuppressReadTracking())
        {
            late.Dispose();
            _ = state.Value;
            Assert.IsEmpty(next.Reads);
        }

        _ = state.Value;
        Assert.Contains((Binding)state, next.Reads);
    }

    /// <summary>A source that keeps its value itself.</summary>
    private sealed class CorrectedValue
    {
        public static readonly BindingAccessor<int> Accessor = new(
            nameof(Value),
            static owner => ((CorrectedValue)owner).Value,
            static (owner, value) => ((CorrectedValue)owner).Value = value)
        {
            AllowReadThenWrite = true,
        };

        private int _value;

        public int Value
        {
            get => BindingManager.Current.GetValue(this, ref _value, Accessor);
            set => BindingManager.Current.SetValue(this, ref _value, value, Accessor);
        }
    }

    private sealed class NotifyingSource
    {
        public static readonly BindingAccessor<string?> Accessor = new("Value", static source => ((NotifyingSource)source)._value, setter: null);

        private string? _value = "before";

        public void Set(string value)
        {
            _value = value;
            BindingManager.Current.NotifyValueChanged(this, Accessor);
        }
    }
}
