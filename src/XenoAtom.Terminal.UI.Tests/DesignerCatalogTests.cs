// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class DesignerCatalogTests
{
    [TestMethod]
    public void DesignerCatalog_UsesGeneratedInheritedAndGenericProperties()
    {
        var label = DesignerControlCatalog.Find(typeof(TextBlock));
        Assert.IsNotNull(label);
        var text = label.Properties.Single(property => property.Name == nameof(TextBlock.Text));
        var visual = new TextBlock("before");
        text.SetValue(visual, "after");
        Assert.AreEqual("after", text.GetValue(visual));

        var enumSelect = DesignerControlCatalog.Find(typeof(EnumSelect<DayOfWeek>));
        Assert.IsNotNull(enumSelect);
        Assert.IsTrue(enumSelect.Properties.Any(property =>
            property.Name == nameof(EnumSelect<DayOfWeek>.Value) && property.PropertyType == typeof(DayOfWeek)));
        Assert.IsTrue(enumSelect.Properties.Any(property => property.Name == nameof(Visual.IsEnabled)));

        var stack = DesignerControlCatalog.Find(typeof(VStack));
        Assert.IsNotNull(stack);
        var parent = new VStack([]);
        Assert.AreEqual("Children", stack.ChildSlot);
        stack.AttachChild!(parent, visual);
        Assert.AreSame(visual, parent.Children.Single());
    }

    [TestMethod]
    public void DesignerCatalog_UsesExplicitGenericClosuresAndPropertyAccessors()
    {
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(NumberBox<double>)));
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(Select<string>)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(NumberBox<int>)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(TabPage)));

        var descriptor = DesignerControlCatalog.Find(typeof(TextBlock))!;
        var enabled = descriptor.Properties.Single(property => property.Name == nameof(Visual.IsEnabled));
        var visual = new TextBlock("ready");
        enabled.SetValue(visual, false);
        Assert.AreEqual(false, enabled.GetValue(visual));
    }

    [TestMethod]
    public void DesignerCatalog_RejectsNullForNonNullableValueProperties()
    {
        var visual = new TextBlock("ready");
        var enabled = DesignerControlCatalog.Find(typeof(TextBlock))!.Properties.Single(p => p.Name == nameof(Visual.IsEnabled));
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => enabled.SetValue(visual, null));
        Assert.AreEqual("value", exception.ParamName);
        Assert.Contains(nameof(Visual.IsEnabled), exception.Message);
        Assert.IsTrue(visual.IsEnabled);

        var chart = new LineChart();
        var minimum = DesignerControlCatalog.Find(typeof(LineChart))!.Properties.Single(p => p.Name == nameof(LineChart.Minimum));
        minimum.SetValue(chart, 5.0);
        minimum.SetValue(chart, null);
        Assert.IsNull(minimum.GetValue(chart));

        var placeholder = new Placeholder();
        var text = DesignerControlCatalog.Find(typeof(Placeholder))!.Properties.Single(p => p.Name == nameof(Placeholder.Text));
        text.SetValue(placeholder, "before");
        text.SetValue(placeholder, null);
        Assert.IsNull(text.GetValue(placeholder));
    }

    [TestMethod]
    public void DesignerCatalog_TypedValueAccessDoesNotBox()
    {
        var entry = DesignerControlCatalog.Find(typeof(TextBlock))!;
        var property = (DesignerProperty<bool>)entry.Properties.Single(p => p.Name == nameof(Visual.IsEnabled));
        var visual = new TextBlock("ready");
        property.SetTypedValue(visual, false);
        Assert.IsFalse(property.GetTypedValue(visual));
        Assert.AreEqual(false, property.GetValue(visual));

        for (var i = 0; i < 10_000; i++) _ = property.GetTypedValue(visual);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = false;
        for (var i = 0; i < 100_000; i++) result |= property.GetTypedValue(visual);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsFalse(result);
        Assert.AreEqual(0L, allocated);
    }

    [TestMethod]
    public void DesignerCatalog_UsesBindableChildSlotsAndExcludesReferences()
    {
        var splitter = DesignerControlCatalog.Find(typeof(HSplitter))!;
        Assert.IsTrue(splitter.NamedSlots.Any(slot => slot.Name == nameof(HSplitter.First)));
        Assert.IsTrue(splitter.NamedSlots.Any(slot => slot.Name == nameof(HSplitter.Second)));
        var popup = DesignerControlCatalog.Find(typeof(Popup))!;
        Assert.IsTrue(popup.NamedSlots.Any(slot => slot.Name == nameof(Popup.Content)));
        Assert.IsFalse(popup.NamedSlots.Any(slot => slot.Name == nameof(Popup.Anchor)));
    }

    [TestMethod]
    public void DesignerCatalog_NamedSlotCanReplaceAndClearChild()
    {
        var descriptor = DesignerControlCatalog.Find(typeof(DockLayout));
        Assert.IsNotNull(descriptor);
        var bottom = descriptor.NamedSlots.Single(slot => slot.Name == nameof(DockLayout.Bottom));
        var parent = new DockLayout();
        var first = new TextBlock("first");
        var second = new TextBlock("second");

        bottom.SetChild(parent, first);
        Assert.AreSame(first, parent.Bottom);
        bottom.SetChild(parent, second);
        Assert.AreSame(second, parent.Bottom);
        bottom.SetChild(parent, null);
        Assert.IsNull(parent.Bottom);
    }
}
