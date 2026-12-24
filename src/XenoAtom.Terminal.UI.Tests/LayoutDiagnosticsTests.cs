// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests what the diagnostics tell about a layout that repeats.
/// </summary>
[TestClass]
public sealed class LayoutDiagnosticsTests
{
    [TestMethod]
    public void OnePass_HasNoReasonToRepeat()
    {
        var text = new State<string>("before");
        using var app = Start(new VStack(new TextBlock(() => text.Value)));

        text.Value = "after";
        app.Tick();

        var diagnostics = app.App.GetFrameDiagnostics();
        Assert.AreEqual(1, diagnostics.LayoutPassCount);
        Assert.IsFalse(diagnostics.IsLayoutUnsettled);
        Assert.IsNull(app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void FrameWithoutLayout_HasNoPass()
    {
        using var app = Start(new TextBlock("text"));
        app.App.RequestGraphicsRender();
        Assert.IsTrue(app.Tick());

        Assert.AreEqual(0, app.App.GetFrameDiagnostics().LayoutPassCount);
    }

    [TestMethod]
    public void ValueWrittenAfterItsReader_IsTheReason()
    {
        var source = new State<int>(3);
        var width = new State<int>(0);
        var writer = new Box(() => 10, () => width.Value = source.Value);
        using var app = Start(new VStack(new Box(() => width.Value), writer));

        source.Value = 7;
        app.Tick();

        var diagnostics = app.App.GetFrameDiagnostics();
        Assert.AreEqual(2, diagnostics.LayoutPassCount);
        Assert.IsFalse(diagnostics.IsLayoutUnsettled);
        Assert.AreEqual("State<Int32>.Value, read by Measure of Box", app.App.GetLayoutRepeatReason());

        app.App.RequestFullRender();
        app.Tick();
        Assert.IsNull(app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void RaisedTrigger_IsNamed()
    {
        var source = new State<int>(3);
        var rowsChanged = new LayoutTrigger(source, "Rows");
        var width = 0;
        var reader = new Box(() =>
        {
            rowsChanged.Track();
            return width;
        });
        var writer = new Box(() => 10, () =>
        {
            if (width != source.Value)
            {
                width = source.Value;
                rowsChanged.Raise();
            }
        });
        using var app = Start(new VStack(reader, writer));

        source.Value = 7;
        app.Tick();

        Assert.AreEqual("State<Int32>.Rows, read by Measure of Box", app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void SizeChangedAfterItsUse_NamesTheVisualAndItsParent()
    {
        var source = new State<int>(3);
        var width = new State<int>(0);
        var writer = new Box(() => 10, () => width.Value = source.Value);
        var child = new Box(() => width.Value);
        using var app = Start(new HStack(writer, new MeasuringInArrange(child, source)));

        source.Value = 7;
        app.Tick();

        Assert.AreEqual("size of Box, already used by MeasuringInArrange", app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void SizeChangedBeforeTheVisualIsMoved_NamesTheParentThatHasUsedIt()
    {
        var source = new State<int>(0);
        var moved = new Box(() => 3);
        var first = new FirstHolder { Child = moved };
        var second = new SecondHolder { IsVisible = false };
        var writer = new Box(() => 10, () =>
        {
            if (source.Value == 1 && first.Child is not null)
            {
                moved.InvalidateMeasure();
                first.Child = null;
                second.Child = moved;
            }
        });
        using var app = Start(new VStack(first, second, writer));

        source.Value = 1;
        app.Tick();

        Assert.AreEqual("size of Box, already used by FirstHolder", app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void ChangeOfAVisualThatIsNotMeasured_DoesNotTellThatItsSizeWasUsed()
    {
        var source = new State<int>(0);
        var hidden = new Box(() => 3);
        var writer = new Box(() => 10, () =>
        {
            if (source.Value == 1)
            {
                hidden.RegisterDynamicUpdate(static visual => visual.MinWidth = 2);
            }
        });
        using var app = Start(new VStack(new VStack(hidden) { IsVisible = false }, writer));

        source.Value = 1;
        app.Tick();

        Assert.AreEqual("change of Box during the layout", app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void MeasureThatNeverSettles_IsTheReason_NotTheArrangeThatTheLimitForces()
    {
        var root = new CyclingVisual();
        using var app = new TerminalAppTestDriver(root);
        app.App.IsFrameDiagnosticsEnabled = true;

        app.Tick();

        Assert.IsTrue(app.App.GetFrameDiagnostics().IsLayoutUnsettled);
        Assert.AreEqual("CyclingVisual.InMeasure, read by Measure of Box", app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void GenericTypes_AreNamedWithTheirArguments()
    {
        Assert.AreEqual("State<List<Int32>[]>", DiagnosticText.GetName(new State<List<int>[]>([])));
        Assert.AreEqual("Int32[,]", DiagnosticText.GetName(new int[1, 1]));
        Assert.AreEqual("KeyCollection", DiagnosticText.GetName(new Dictionary<int, string>().Keys));
    }

    [TestMethod]
    [DataRow("Widget`Custom", true)]
    [DataRow("Widget`", true)]
    [DataRow("Widget`5", true)]
    [DataRow("Widget`99999999999", true)]
    [DataRow("Widget`0", false)]
    [DataRow("Widget`1", false)]
    public void TypeOfAnotherCompiler_KeepsItsName(string name, bool isGeneric)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Demo"), AssemblyBuilderAccess.RunAndCollect);
        var builder = assembly.DefineDynamicModule("Demo").DefineType(name, TypeAttributes.Public);
        if (isGeneric)
        {
            builder.DefineGenericParameters("T");
        }

        var type = builder.CreateType();
        Assert.AreEqual(name, DiagnosticText.GetName(Activator.CreateInstance(isGeneric ? type.MakeGenericType(typeof(int)) : type)!));
    }

    [TestMethod]
    public void FrameDiagnostics_StayUnmanaged() => Assert.IsFalse(RuntimeHelpers.IsReferenceOrContainsReferences<TerminalFrameDiagnostics>());

    [TestMethod]
    public void LayoutThatNeverSettles_IsReported()
    {
        var source = new State<int>(0);
        var width = new State<int>(1);
        var next = 1;
        var writer = new Box(() => 10, () =>
        {
            // The width that the other box has just used is never the one that this one asks for.
            _ = source.Value;
            using (BindingManager.Current.SuppressReadTracking())
            {
                if (source.Value > 0)
                {
                    width.Value = next = 3 - next;
                }
            }
        }, dependsOn: () => _ = width.Value);
        using var app = Start(new VStack(new Box(() => width.Value), writer));

        source.Value = 1;
        app.Tick();

        var diagnostics = app.App.GetFrameDiagnostics();
        Assert.AreEqual(8, diagnostics.LayoutPassCount);
        Assert.IsTrue(diagnostics.IsLayoutUnsettled);
        Assert.AreEqual("State<Int32>.Value, read by Measure of Box", app.App.GetLayoutRepeatReason());
    }

    [TestMethod]
    public void Overlay_KeepsTheLastRepeat()
    {
        var source = new State<int>(3);
        var width = new State<int>(0);
        var writer = new Box(() => 10, () => width.Value = source.Value);
        using var app = new LayoutTestApp(new VStack(new Box(() => width.Value), writer), 100, 40);
        app.App.IsDebugOverlayVisible = true;
        app.Tick();
        Assert.Contains("|Layout: no pass ", ReadTerminal(app));

        source.Value = 7;
        app.Tick();
        app.Tick();

        var screen = ReadTerminal(app);
        Assert.Contains("Layout: no pass  Last repeat: 2 passes  ", screen);
        Assert.Contains("Layout: Last repeat for State<Int32>.Value, read by Measure of Box", screen);
    }

    private static LayoutTestApp Start(Visual root)
    {
        var app = new LayoutTestApp(root, 30, 4);
        app.App.IsFrameDiagnosticsEnabled = true;
        return app;
    }

    /// <summary>Gets what the terminal shows, with the overlay that the frame itself does not hold.</summary>
    private static string ReadTerminal(LayoutTestApp app)
    {
        var screen = new AnsiTestScreen(100, 40);
        screen.Apply(app.Driver.Backend.GetOutText());
        return screen.GetText();
    }

    /// <summary>A visual of one row that runs an action when it is arranged.</summary>
    private sealed class Box(Func<int> width, Action? arrange = null, Action? dependsOn = null) : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            dependsOn?.Invoke();
            return SizeHints.Fixed(new Size(width(), 1));
        }

        protected override void ArrangeCore(in Rectangle finalRect) => arrange?.Invoke();
    }

    /// <summary>Holds a visual that can move to another holder.</summary>
    private abstract class Holder : Visual
    {
        private Visual? _child;

        public Visual? Child
        {
            get => _child;
            set => ReplaceChild(ref _child, value);
        }

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index) => _child!;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => _child?.Measure(constraints) ?? SizeHints.Fixed(Size.Zero);

        protected override void ArrangeCore(in Rectangle finalRect) => _child?.Arrange(finalRect);
    }

    private sealed class FirstHolder : Holder;

    private sealed class SecondHolder : Holder;

    /// <summary>Raises a trigger that its child has read, both when it is measured and when it is arranged.</summary>
    private sealed class CyclingVisual : ContentVisual
    {
        private readonly LayoutTrigger _inMeasure;
        private readonly LayoutTrigger _inArrange;

        public CyclingVisual()
        {
            _inMeasure = new LayoutTrigger(this, "InMeasure");
            _inArrange = new LayoutTrigger(this, "InArrange");
            Content = new Box(() => 5, _inArrange.Track, dependsOn: _inMeasure.Track);
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var hints = Content!.Measure(constraints);
            _inMeasure.Raise();
            return hints;
        }

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            Content!.Arrange(finalRect);
            _inArrange.Raise();
        }
    }

    /// <summary>Takes the size of its child, and measures the child again when it is arranged, which every change of a state causes.</summary>
    private sealed class MeasuringInArrange : Visual
    {
        private readonly Visual _child;
        private readonly State<int> _state;

        public MeasuringInArrange(Visual child, State<int> state)
        {
            _child = child;
            _state = state;
            AttachChild(child);
        }

        protected override int ChildrenCount => 1;

        protected override Visual GetChild(int index) => _child;

        protected override SizeHints MeasureCore(in LayoutConstraints constraints) => SizeHints.Fixed(_child.Measure(constraints).Natural);

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            _ = _state.Value;
            _child.Measure(new LayoutConstraints(0, finalRect.Width, 0, finalRect.Height));
            _child.Arrange(finalRect);
        }
    }
}
