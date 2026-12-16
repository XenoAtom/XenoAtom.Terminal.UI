// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Ansi;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Testing;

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
}
