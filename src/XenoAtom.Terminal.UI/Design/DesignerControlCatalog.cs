// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Design;

/// <summary>Describes a writable visual property.</summary>
public abstract class DesignerProperty
{
    /// <summary>Initializes a property descriptor.</summary>
    /// <param name="name">The CLR property name.</param>
    /// <param name="propertyType">The CLR property type.</param>
    protected DesignerProperty(string name, Type propertyType)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(propertyType);
        Name = name;
        PropertyType = propertyType;
    }

    /// <summary>Gets the CLR property name.</summary>
    public string Name { get; }

    /// <summary>Gets the CLR property type.</summary>
    public Type PropertyType { get; }

    /// <summary>Reads the property from a compatible visual.</summary>
    /// <param name="visual">The compatible visual to read.</param>
    /// <returns>The current property value.</returns>
    public abstract object? GetValue(Visual visual);

    /// <summary>Writes the property on a compatible visual.</summary>
    /// <param name="visual">The compatible visual to update.</param>
    /// <param name="value">The new property value.</param>
    /// <exception cref="ArgumentNullException">The value is null and the property has a non-nullable value type.</exception>
    public abstract void SetValue(Visual visual, object? value);
}

/// <summary>Exposes typed property accessors without boxing value types.</summary>
/// <typeparam name="T">The property type.</typeparam>
public abstract class DesignerProperty<T> : DesignerProperty
{
    internal DesignerProperty(string name) : base(name, typeof(T))
    {
    }

    /// <inheritdoc />
    public sealed override object? GetValue(Visual visual) => GetTypedValue(visual);

    /// <inheritdoc />
    public sealed override void SetValue(Visual visual, object? value)
    {
        if (value is null && default(T) is not null)
        {
            throw new ArgumentNullException(nameof(value), $"Property '{Name}' of type {typeof(T)} does not accept null.");
        }
        SetTypedValue(visual, (T)value!);
    }

    /// <summary>Reads the property from a compatible visual.</summary>
    /// <param name="visual">The compatible visual to read.</param>
    /// <returns>The current property value.</returns>
    public abstract T GetTypedValue(Visual visual);

    /// <summary>Writes the property on a compatible visual.</summary>
    /// <param name="visual">The compatible visual to update.</param>
    /// <param name="value">The new property value.</param>
    public abstract void SetTypedValue(Visual visual, T value);
}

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
    /// <param name="type">The visual type to look up.</param>
    /// <returns>The descriptor, if registered.</returns>
    public static DesignerControl? Find(Type type) => FindGenerated(type);

    private static partial DesignerControl? FindGenerated(Type type);


}
