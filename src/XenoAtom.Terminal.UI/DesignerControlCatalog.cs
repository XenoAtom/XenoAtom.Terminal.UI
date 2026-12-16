// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Design;

/// <summary>Describes a writable visual property.</summary>
/// <param name="Name">The CLR property name.</param>
/// <param name="PropertyType">The CLR property type.</param>
/// <param name="GetValue">Reads the property from a compatible visual.</param>
/// <param name="SetValue">Writes the property on a compatible visual.</param>
public record DesignerProperty(
    string Name, Type PropertyType, Func<Visual, object?> GetValue, Action<Visual, object?> SetValue);

/// <summary>Exposes typed accessors for a value-type property without boxing.</summary>
public sealed record DesignerValueProperty<T>(
    string Name, Func<Visual, object?> GetValue, Action<Visual, object?> SetValue,
    Func<Visual, T> GetTypedValue, Action<Visual, T> SetTypedValue)
    : DesignerProperty(Name, typeof(T), GetValue, SetValue);

/// <summary>A named location that owns a visual.</summary>
/// <param name="Name">The CLR property name.</param>
/// <param name="SetChild">Attaches or clears the visual in that location.</param>
public sealed record DesignerChildSlot(string Name, Action<Visual, Visual?> SetChild);

/// <summary>Describes a visual's construction, editable properties, and child slots.</summary>
/// <param name="VisualType">The type accepted by these accessors.</param>
/// <param name="Create">The default factory, if the visual can be constructed without arguments.</param>
/// <param name="Properties">The editable properties supported by this catalog.</param>
/// <param name="ChildSlot">The conventional child slot name, if present.</param>
/// <param name="AttachChild">The operation to attach a child, if supported.</param>
public sealed record DesignerControl(
    Type VisualType, Func<Visual>? Create, IReadOnlyList<DesignerProperty> Properties,
    string? ChildSlot = null, Action<Visual, Visual>? AttachChild = null)
{
    /// <summary>Gets named single-child locations in this visual.</summary>
    public IReadOnlyList<DesignerChildSlot> NamedSlots { get; init; } = [];
}

/// <summary>Provides generated authoring metadata for built-in terminal visuals.</summary>
public static partial class DesignerControlCatalog
{
    /// <summary>Finds the descriptor for the specified type, or returns null for an unsupported type.</summary>
    public static DesignerControl? Find(Type type) => FindGenerated(type);

    private static partial DesignerControl? FindGenerated(Type type);


}
