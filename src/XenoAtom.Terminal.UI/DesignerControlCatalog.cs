// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Design;

/// <summary>Describes a writable visual property.</summary>
/// <param name="name">The CLR property name.</param>
/// <param name="propertyType">The CLR property type.</param>
/// <param name="getValue">Reads the property from a compatible visual.</param>
/// <param name="setValue">Writes the property on a compatible visual.</param>
public class DesignerProperty(string name, Type propertyType, Func<Visual, object?> getValue, Action<Visual, object?> setValue)
{
    /// <summary>Gets the CLR property name.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the CLR property type.</summary>
    public Type PropertyType { get; } = propertyType;

    private protected Func<Visual, object?>? Getter = getValue;
    private protected Action<Visual, object?>? Setter = setValue;

    /// <summary>Gets the callback that reads the property.</summary>
    public virtual Func<Visual, object?> GetValue => Getter!;

    /// <summary>Gets the callback that writes the property.</summary>
    public virtual Action<Visual, object?> SetValue => Setter!;
}

/// <summary>Exposes typed accessors for a value-type property without boxing.</summary>
/// <typeparam name="T">The property value type.</typeparam>
public abstract class DesignerValueProperty<T> : DesignerProperty
{
    internal DesignerValueProperty(string name)
        : base(name, typeof(T), null!, null!)
    {
    }

    /// <inheritdoc />
    public sealed override Func<Visual, object?> GetValue =>
        Volatile.Read(ref Getter) ?? InitializeGetter();

    /// <inheritdoc />
    public sealed override Action<Visual, object?> SetValue =>
        Volatile.Read(ref Setter) ?? InitializeSetter();

    private Func<Visual, object?> InitializeGetter()
    {
        Func<Visual, object?> callback = ReadBoxed;
        return Interlocked.CompareExchange(ref Getter, callback, null) ?? callback;
    }

    private Action<Visual, object?> InitializeSetter()
    {
        Action<Visual, object?> callback = WriteBoxed;
        return Interlocked.CompareExchange(ref Setter, callback, null) ?? callback;
    }

    private object? ReadBoxed(Visual visual) => GetTypedValue(visual);

    private void WriteBoxed(Visual visual, object? value) => SetTypedValue(visual, (T)value!);

    /// <summary>Reads the property from a compatible visual.</summary>
    public abstract T GetTypedValue(Visual visual);

    /// <summary>Writes the property on a compatible visual.</summary>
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
    public static DesignerControl? Find(Type type) => FindGenerated(type);

    private static partial DesignerControl? FindGenerated(Type type);


}
