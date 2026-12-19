// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;

// The designer metadata API is experimental.
#pragma warning disable XATUIEXP001

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class DesignerCatalogTests
{
    [TestMethod]
    public void Controls_ListsEveryDescriptorOnceInTypeOrder()
    {
        var controls = DesignerControlCatalog.Controls;

        Assert.AreSame(controls, DesignerControlCatalog.Controls);
        Assert.IsTrue(controls.Any(control => control.VisualType == typeof(TextBlock)));
        Assert.IsTrue(controls.Any(control => control.VisualType == typeof(Visual)));
        Assert.HasCount(controls.Count, controls.Select(control => control.VisualType).Distinct().ToArray());
        foreach (var control in controls)
        {
            Assert.AreSame(control, DesignerControlCatalog.Find(control.VisualType), control.VisualType.ToString());
        }

        var names = controls.Where(control => !control.VisualType.IsGenericType).Select(control => control.VisualType.FullName!).ToArray();
        CollectionAssert.AreEqual(names.Order(StringComparer.Ordinal).ToArray(), names);
    }

    [TestMethod]
    public void Find_MatchesTheExactTypeOnly()
    {
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(NumberBox<double>)));
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(NumberBox<int>)));
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(Slider<int>)));
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(Select<string>)));
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(EnumSelect<DayOfWeek>)));

        Assert.IsNull(DesignerControlCatalog.Find(typeof(NumberBox<long>)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(NumberBox<>)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(TabPage)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(CustomControl)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(string)));
        Assert.Throws<ArgumentNullException>(() => DesignerControlCatalog.Find(null!));
    }

    [TestMethod]
    public void EnumEditor_IsDescribedForTheEnumOfEveryEditableProperty()
    {
        var enumTypes = DesignerControlCatalog.Controls
            .SelectMany(control => control.Properties)
            .Select(property => Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType)
            .Where(type => type.IsEnum)
            .Distinct()
            .ToArray();

        Assert.Contains(typeof(TextAlignment), enumTypes);
        foreach (var enumType in enumTypes)
        {
            var editor = DesignerControlCatalog.Find(typeof(EnumSelect<>).MakeGenericType(enumType));
            Assert.IsNotNull(editor, enumType.ToString());
            Assert.AreEqual(enumType, editor.FindProperty("Value")!.PropertyType);
        }
    }

    [TestMethod]
    public void Create_ReturnsADefaultInstanceOfTheDescribedType()
    {
        foreach (var control in DesignerControlCatalog.Controls)
        {
            if (control.CanCreate)
            {
                Assert.AreEqual(control.VisualType, control.Create().GetType());
            }
        }

        var visual = DesignerControlCatalog.Find(typeof(Visual))!;
        Assert.IsFalse(visual.CanCreate);
        Assert.Throws<InvalidOperationException>(() => visual.Create());
        Assert.IsTrue(DesignerControlCatalog.Find(typeof(TextBlock))!.CanCreate);

        // A constructor whose parameters are all optional counts.
        Assert.IsInstanceOfType<VScrollBar>(DesignerControlCatalog.Find(typeof(VScrollBar))!.Create());
        Assert.IsInstanceOfType<HScrollBar>(DesignerControlCatalog.Find(typeof(HScrollBar))!.Create());
    }

    [TestMethod]
    public void EveryPropertyAndSlot_ReadsFromADefaultInstance()
    {
        foreach (var control in DesignerControlCatalog.Controls)
        {
            if (!control.CanCreate)
            {
                continue;
            }

            var visual = control.Create();
            foreach (var property in control.Properties)
            {
                var value = property.GetValue(visual);
                Assert.IsTrue(value is null || property.PropertyType.IsInstanceOfType(value), $"{control.VisualType}.{property.Name}");
                Assert.IsTrue(property.DeclaringType.IsInstanceOfType(visual), $"{control.VisualType}.{property.Name}");
            }

            foreach (var slot in control.Slots)
            {
                if (slot.Kind == DesignerChildSlotKind.Collection)
                {
                    Assert.IsNotNull(slot.GetChildren(visual), $"{control.VisualType}.{slot.Name}");
                }
                else
                {
                    _ = slot.GetChild(visual);
                }
            }

            if (control.DefaultSlot is { } defaultSlot)
            {
                Assert.Contains(defaultSlot, control.Slots);
            }
        }
    }

    [TestMethod]
    public void InheritedProperty_IsOneDescriptorSharedByItsControls()
    {
        var textBlock = DesignerControlCatalog.Find(typeof(TextBlock))!;
        var border = DesignerControlCatalog.Find(typeof(Border))!;
        var enumSelect = DesignerControlCatalog.Find(typeof(EnumSelect<DayOfWeek>))!;

        var enabled = textBlock.FindProperty(nameof(Visual.IsEnabled));
        Assert.IsNotNull(enabled);
        Assert.AreEqual(typeof(Visual), enabled.DeclaringType);
        Assert.AreEqual(typeof(bool), enabled.PropertyType);
        Assert.AreSame(enabled, border.FindProperty(nameof(Visual.IsEnabled)));
        Assert.AreSame(enabled, enumSelect.FindProperty(nameof(Visual.IsEnabled)));
        Assert.AreSame(border.FindSlot(nameof(Border.Content)), DesignerControlCatalog.Find(typeof(Button))!.FindSlot(nameof(Button.Content)));

        var text = textBlock.FindProperty(nameof(TextBlock.Text))!;
        Assert.AreEqual(typeof(TextBlock), text.DeclaringType);
        var visual = new TextBlock("before");
        text.SetValue(visual, "after");
        Assert.AreEqual("after", text.GetValue(visual));

        var value = enumSelect.FindProperty(nameof(EnumSelect<DayOfWeek>.Value))!;
        Assert.AreEqual(typeof(DayOfWeek), value.PropertyType);
        Assert.IsNull(textBlock.FindProperty("Missing"));
    }

    [TestMethod]
    public void SetValue_ChecksNullAndTheValueType()
    {
        var visual = new TextBlock("ready");
        var enabled = DesignerControlCatalog.Find(typeof(TextBlock))!.FindProperty(nameof(Visual.IsEnabled))!;
        Assert.IsFalse(enabled.AcceptsNull);
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => enabled.SetValue(visual, null));
        Assert.AreEqual("value", exception.ParamName);
        Assert.Contains(nameof(Visual.IsEnabled), exception.Message);
        Assert.ThrowsExactly<ArgumentException>(() => enabled.SetValue(visual, "true"));
        Assert.IsTrue(visual.IsEnabled);
        enabled.SetValue(visual, false);
        Assert.AreEqual(false, enabled.GetValue(visual));

        var chart = new LineChart();
        var minimum = DesignerControlCatalog.Find(typeof(LineChart))!.FindProperty(nameof(LineChart.Minimum))!;
        Assert.IsTrue(minimum.AcceptsNull);
        minimum.SetValue(chart, 5.0);
        Assert.AreEqual(5.0, minimum.GetValue(chart));
        minimum.SetValue(chart, null);
        Assert.IsNull(minimum.GetValue(chart));

        var placeholder = new Placeholder();
        var text = DesignerControlCatalog.Find(typeof(Placeholder))!.FindProperty(nameof(Placeholder.Text))!;
        Assert.IsTrue(text.AcceptsNull);
        text.SetValue(placeholder, "before");
        text.SetValue(placeholder, null);
        Assert.IsNull(text.GetValue(placeholder));

        // A property of another control does not apply.
        Assert.Throws<InvalidCastException>(() => text.GetValue(visual));
        Assert.Throws<ArgumentNullException>(() => text.GetValue(null!));
    }

    [TestMethod]
    public void TypedValueAccess_DoesNotAllocate()
    {
        var entry = DesignerControlCatalog.Find(typeof(TextBlock))!;
        var property = (DesignerProperty<bool>)entry.FindProperty(nameof(Visual.IsEnabled))!;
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
    public void InteractionState_IsNotEditable()
    {
        var textBox = DesignerControlCatalog.Find(typeof(TextBox))!;
        Assert.IsNotNull(textBox.FindProperty(nameof(TextBox.Text)));
        Assert.IsNull(textBox.FindProperty(nameof(TextBox.CaretIndex)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(Button))!.FindProperty(nameof(Button.IsPressed)));
        Assert.IsNull(DesignerControlCatalog.Find(typeof(ScrollViewer))!.FindProperty(nameof(ScrollViewer.VerticalOffset)));
    }

    [TestMethod]
    public void CollectionSlot_EditsTheLiveListOfChildren()
    {
        var stack = DesignerControlCatalog.Find(typeof(VStack))!;
        var slot = stack.DefaultSlot;
        Assert.IsNotNull(slot);
        Assert.AreEqual(nameof(VStack.Children), slot.Name);
        Assert.AreEqual(DesignerChildSlotKind.Collection, slot.Kind);
        Assert.AreEqual(typeof(Panel), slot.DeclaringType);
        Assert.AreSame(slot, DesignerControlCatalog.Find(typeof(HStack))!.DefaultSlot);

        var parent = new VStack();
        var first = new TextBlock("first");
        var second = new TextBlock("second");
        var children = slot.GetChildren(parent);
        children.Add(second);
        children.Insert(0, first);
        Assert.AreSame(parent, first.Parent);
        CollectionAssert.AreEqual(new Visual[] { first, second }, parent.Children.ToArray());

        children.Remove(first);
        Assert.IsNull(first.Parent);
        Assert.AreSame(second, parent.Children.Single());

        Assert.Throws<InvalidOperationException>(() => slot.GetChild(parent));
        Assert.Throws<InvalidOperationException>(() => slot.SetChild(parent, first));
    }

    [TestMethod]
    public void SingleSlot_ReplacesAndClearsItsChild()
    {
        var descriptor = DesignerControlCatalog.Find(typeof(DockLayout))!;
        var bottom = descriptor.FindSlot(nameof(DockLayout.Bottom));
        Assert.IsNotNull(bottom);
        Assert.AreEqual(DesignerChildSlotKind.Single, bottom.Kind);
        Assert.IsTrue(bottom.AcceptsNull);
        Assert.AreEqual(nameof(DockLayout.Content), descriptor.DefaultSlot?.Name);

        var parent = new DockLayout();
        var first = new TextBlock("first");
        var second = new TextBlock("second");
        bottom.SetChild(parent, first);
        Assert.AreSame(first, bottom.GetChild(parent));
        bottom.SetChild(parent, second);
        Assert.AreSame(second, parent.Bottom);
        Assert.IsNull(first.Parent);

        // A child that is already placed elsewhere is refused, and the current child stays.
        var owned = new TextBlock("owned");
        _ = new Border(owned);
        Assert.Throws<InvalidOperationException>(() => bottom.SetChild(parent, owned));
        Assert.AreSame(second, parent.Bottom);
        Assert.AreSame(parent, second.Parent);

        bottom.SetChild(parent, null);
        Assert.IsNull(parent.Bottom);
        Assert.Throws<InvalidOperationException>(() => bottom.GetChildren(parent));
    }

    [TestMethod]
    public void SingleSlot_RefusesAnOwnedChildAlsoWhenTheControlAttachesItLater()
    {
        // These controls store the visual and attach it to an inner host when they prepare their children.
        foreach (var (type, name) in new[] { (typeof(PromptEditor), nameof(PromptEditor.Prompt)), (typeof(ScrollViewer), nameof(ScrollViewer.Content)), (typeof(Toast), nameof(Toast.Action)) })
        {
            var descriptor = DesignerControlCatalog.Find(type)!;
            var slot = descriptor.FindSlot(name)!;
            var parent = descriptor.Create();
            var current = new TextBlock("current");
            slot.SetChild(parent, current);

            var owned = new TextBlock("owned");
            _ = new Border(owned);
            Assert.Throws<InvalidOperationException>(() => slot.SetChild(parent, owned), name);
            Assert.Throws<InvalidOperationException>(() => slot.SetChild(parent, parent), name);
            Assert.AreSame(current, slot.GetChild(parent), name);

            // Setting the current child again changes nothing.
            slot.SetChild(parent, current);
            Assert.AreSame(current, slot.GetChild(parent), name);
        }
    }

    [TestMethod]
    public void Slots_AreTheVisualsAControlHostsAndNotItsReferences()
    {
        var splitter = DesignerControlCatalog.Find(typeof(HSplitter))!;
        Assert.IsNotNull(splitter.FindSlot(nameof(HSplitter.First)));
        Assert.IsNotNull(splitter.FindSlot(nameof(HSplitter.Second)));
        Assert.IsNull(splitter.DefaultSlot);

        // Each slot is listed once, the default one included.
        var border = DesignerControlCatalog.Find(typeof(Border))!;
        Assert.AreSame(border.DefaultSlot, border.Slots.Single());

        // The anchor of a popup refers to a visual that lives elsewhere.
        var popup = DesignerControlCatalog.Find(typeof(Popup))!;
        Assert.IsNotNull(popup.FindSlot(nameof(Popup.Content)));
        Assert.IsNull(popup.FindSlot(nameof(Popup.Anchor)));

        // Visuals that a control attaches itself are still authored.
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(PromptEditor))!.FindSlot(nameof(PromptEditor.Prompt)));
        var toast = DesignerControlCatalog.Find(typeof(Toast))!;
        Assert.IsNotNull(toast.FindSlot(nameof(Toast.Title)));
        Assert.IsNotNull(toast.FindSlot(nameof(Toast.Action)));
        Assert.IsNotNull(DesignerControlCatalog.Find(typeof(TooltipHost))!.FindSlot(nameof(TooltipHost.TooltipContent)));

        // A select presents its selected item in the content it inherits.
        Assert.IsEmpty(DesignerControlCatalog.Find(typeof(Select<string>))!.Slots);
        Assert.IsEmpty(DesignerControlCatalog.Find(typeof(EnumSelect<DayOfWeek>))!.Slots);
    }

    [TestMethod]
    public void CustomControl_IsDescribedWithTheSameTypes()
    {
        var count = new CountProperty();
        var content = new DesignerChildSlot(
            nameof(CustomControl.Content),
            typeof(CustomControl),
            static visual => ((CustomControl)visual).Content,
            static (visual, child) => ((CustomControl)visual).Content = child,
            acceptsNull: true);
        var descriptor = new DesignerControl(typeof(CustomControl), static () => new CustomControl(), [count], [content], content);

        Assert.IsTrue(descriptor.CanCreate);
        var visual = descriptor.Create();
        descriptor.FindProperty(nameof(CustomControl.Count))!.SetValue(visual, 3);
        Assert.AreEqual(3, count.GetTypedValue(visual));
        var child = new TextBlock("child");
        descriptor.DefaultSlot!.SetChild(visual, child);
        Assert.AreSame(visual, child.Parent);

        // A factory that returns another control is refused when it is used.
        var wrongFactory = new DesignerControl(typeof(CustomControl), static () => new TextBlock(), [], [], null);
        Assert.Throws<InvalidOperationException>(() => wrongFactory.Create());

        Assert.Throws<ArgumentException>(() => new DesignerControl(typeof(string), null, [], [], null));
        Assert.Throws<ArgumentException>(() => new DesignerControl(typeof(NumberBox<>), null, [], [], null));
        Assert.Throws<ArgumentException>(() => new DesignerControl(typeof(CustomControl), null, [count, count], [], null));
        Assert.Throws<ArgumentException>(() => new DesignerControl(typeof(CustomControl), null, [], [], content));
        Assert.Throws<ArgumentException>(() => new DesignerControl(typeof(TextBlock), null, [count], [], null));
        Assert.Throws<ArgumentException>(() => new DesignerChildSlot("Items", typeof(string), static _ => []));
    }

    private sealed class CustomControl : ContentVisual
    {
        public int Count { get; set; }
    }

    private sealed class CountProperty() : DesignerProperty<int>(nameof(CustomControl.Count), typeof(CustomControl), acceptsNull: false)
    {
        public override int GetTypedValue(Visual visual) => ((CustomControl)visual).Count;

        public override void SetTypedValue(Visual visual, int value) => ((CustomControl)visual).Count = value;
    }
}
