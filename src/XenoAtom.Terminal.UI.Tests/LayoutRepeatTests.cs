// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;

// The designer metadata API is experimental.
#pragma warning disable XATUIEXP001

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests that a layout that is repeated without any change gives the same result. The layout loop relies on it.
/// </summary>
[TestClass]
public sealed class LayoutRepeatTests
{
    [TestMethod]
    public void DefaultInstanceOfEveryControl_KeepsItsLayout()
    {
        foreach (var control in DesignerControlCatalog.Controls)
        {
            if (control.CanCreate)
            {
                VerifyKeepsItsLayout(control.VisualType.Name, control.Create());
            }
        }
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(60)]
    public void ScrollableContent_KeepsItsLayout(int count)
    {
        VerifyKeepsItsLayout("VStack", new ScrollViewer(CreateRows(count)));
        VerifyKeepsItsLayout("Wrapped text", new ScrollViewer(new TextBlock(CreateText(count)) { Wrap = true }));
        VerifyKeepsItsLayout("ListBox", new ScrollViewer(new ListBox<string>(CreateItems(count))));
        VerifyKeepsItsLayout("OptionList", new ScrollViewer(new OptionList<string>(CreateItems(count))));
        VerifyKeepsItsLayout("SelectionList", new ScrollViewer(new SelectionList<string>(CreateItems(count))));
        VerifyKeepsItsLayout("RadioButtonList", new ScrollViewer(new RadioButtonList<string>(CreateItems(count))));
        VerifyKeepsItsLayout("TreeView", new ScrollViewer(new TreeView(CreateItems(count).Select(static item => new TreeNode(new TextBlock(item))).ToArray())));
        VerifyKeepsItsLayout("TextArea", new ScrollViewer(new TextArea(string.Join('\n', CreateItems(count)))));
        VerifyKeepsItsLayout("CodeEditor", new ScrollViewer(new CodeEditor(string.Join('\n', CreateItems(count)))));
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(60)]
    public void Popup_KeepsItsLayout(int count)
    {
        using var app = new LayoutTestApp(new VStack(new TextBlock("background")), 80, 24);
        new Popup { IsDraggable = true, Content = new Border(CreateRows(count)) }.Show();
        app.Settle();

        VerifyKeepsItsLayout($"Popup with {count} rows", app);
    }

    private static void VerifyKeepsItsLayout(string name, Visual visual)
    {
        using var app = new LayoutTestApp(new DockLayout().Content(visual), 50, 16);
        VerifyKeepsItsLayout(name, app);
    }

    private static void VerifyKeepsItsLayout(string name, LayoutTestApp app)
    {
        var layout = app.GetLayout();

        app.ArrangeAgain();
        CollectionAssert.AreEqual(layout, app.GetLayout(), $"{name}: arranged again");

        app.LayOutFromScratch();
        CollectionAssert.AreEqual(layout, app.GetLayout(), $"{name}: laid out from scratch");
    }

    private static VStack CreateRows(int count) => new(CreateItems(count).Select(static item => (Visual)new TextBlock(item)).ToArray());

    private static string[] CreateItems(int count) => Enumerable.Range(0, count).Select(static i => $"item number {i:00}").ToArray();

    private static string CreateText(int count) => string.Join(' ', CreateItems(count));
}
