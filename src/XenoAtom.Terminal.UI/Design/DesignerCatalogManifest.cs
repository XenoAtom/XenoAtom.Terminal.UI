// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;

// What the designer catalog cannot find by convention is registered here. The source generator reads these attributes
// (see DesignerCatalogModel in XenoAtom.Terminal.UI.SourceGen); they are not emitted in the assembly.

// A generic control is described closed over the type arguments listed here. Register at least one for a new public
// generic control (warning XATUI009 otherwise), and the ones an authoring tool is expected to offer.
[assembly: DesignerCatalogControl(typeof(DataPresenter<object>))]
[assembly: DesignerCatalogControl(typeof(ListBox<string>))]
[assembly: DesignerCatalogControl(typeof(NumberBox<double>))]
[assembly: DesignerCatalogControl(typeof(NumberBox<int>))]
[assembly: DesignerCatalogControl(typeof(OptionList<string>))]
[assembly: DesignerCatalogControl(typeof(RadioButtonList<string>))]
[assembly: DesignerCatalogControl(typeof(Select<string>))]
[assembly: DesignerCatalogControl(typeof(SelectionList<string>))]
[assembly: DesignerCatalogControl(typeof(Slider<double>))]
[assembly: DesignerCatalogControl(typeof(Slider<int>))]
[assembly: DesignerCatalogControl(typeof(EnumSelect<ConsoleColor>))]
[assembly: DesignerCatalogControl(typeof(EnumSelect<DayOfWeek>))]

// The control that edits an enum value: it is also described closed over the enum type of every editable property,
// so that a tool can create an editor for each of them.
[assembly: DesignerCatalogEnumEditor(typeof(EnumSelect<>))]

// Select<T> presents the selected item in the Content it inherits: a child placed there is overwritten.
[assembly: DesignerCatalogExclude(typeof(Select<>), nameof(Select<>.Content))]

// Interaction state that the control changes itself while it is used (caret, pressed, scroll position) is not
// authored. The value of a control (text, selection, checked) stays editable.
[assembly: DesignerCatalogExclude(typeof(Button), nameof(Button.IsPressed))]
[assembly: DesignerCatalogExclude(typeof(ScrollViewer), nameof(ScrollViewer.HorizontalOffset))]
[assembly: DesignerCatalogExclude(typeof(ScrollViewer), nameof(ScrollViewer.VerticalOffset))]
[assembly: DesignerCatalogExclude(typeof(TabControl), nameof(TabControl.FirstVisibleIndex))]
[assembly: DesignerCatalogExclude(typeof(TextEditorBase), nameof(TextEditorBase.CaretIndex))]

namespace XenoAtom.Terminal.UI.Design;

/// <summary>
/// Registers a closed generic control in the designer catalog.
/// </summary>
/// <param name="controlType">The control closed over representative type arguments.</param>
[Conditional("XENOATOM_DESIGNER_CATALOG_MANIFEST")]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
internal sealed class DesignerCatalogControlAttribute(Type controlType) : Attribute
{
    public Type ControlType { get; } = controlType;
}

/// <summary>
/// Registers the generic control, with one type parameter, that the catalog describes closed over each enum type used
/// by an editable property.
/// </summary>
/// <param name="controlType">The open generic control.</param>
[Conditional("XENOATOM_DESIGNER_CATALOG_MANIFEST")]
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class DesignerCatalogEnumEditorAttribute(Type controlType) : Attribute
{
    public Type ControlType { get; } = controlType;
}

/// <summary>
/// Keeps a member out of the editable properties and the child slots of a control and of the controls derived from it.
/// </summary>
/// <param name="controlType">The control, open when it is generic.</param>
/// <param name="memberName">The name of the property.</param>
[Conditional("XENOATOM_DESIGNER_CATALOG_MANIFEST")]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
internal sealed class DesignerCatalogExcludeAttribute(Type controlType, string memberName) : Attribute
{
    public Type ControlType { get; } = controlType;

    public string MemberName { get; } = memberName;
}
