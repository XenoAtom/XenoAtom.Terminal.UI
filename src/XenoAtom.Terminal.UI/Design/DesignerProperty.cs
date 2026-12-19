// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Terminal.UI.Design;

/// <summary>
/// Describes an editable property of a visual: a public writable property whose type an authoring tool can edit.
/// </summary>
/// <remarks>
/// A descriptor is shared by every control that inherits the property. Derive from <see cref="DesignerProperty{T}"/> to
/// describe a property of your own control.
/// </remarks>
[Experimental(DesignerDiagnostics.ExperimentalId)]
public abstract class DesignerProperty
{
    private protected DesignerProperty(string name, Type propertyType, Type declaringType, bool acceptsNull)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(declaringType);
        if (!typeof(Visual).IsAssignableFrom(declaringType))
        {
            throw new ArgumentException($"The declaring type {declaringType} is not a visual.", nameof(declaringType));
        }

        Name = name;
        PropertyType = propertyType;
        DeclaringType = declaringType;
        AcceptsNull = acceptsNull;
    }

    /// <summary>
    /// Gets the CLR property name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the CLR property type.
    /// </summary>
    public Type PropertyType { get; }

    /// <summary>
    /// Gets the visual type that declares the property. The accessors accept this type and the types derived from it.
    /// </summary>
    public Type DeclaringType { get; }

    /// <summary>
    /// Gets a value indicating whether the property accepts <see langword="null"/>: a nullable value type, or a
    /// reference type that is not annotated as non-nullable.
    /// </summary>
    public bool AcceptsNull { get; }

    /// <summary>
    /// Reads the property from a visual.
    /// </summary>
    /// <param name="visual">A visual of <see cref="DeclaringType"/>.</param>
    /// <returns>The current property value, boxed when it is a value type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="visual"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidCastException"><paramref name="visual"/> is not of <see cref="DeclaringType"/>.</exception>
    public abstract object? GetValue(Visual visual);

    /// <summary>
    /// Writes the property on a visual.
    /// </summary>
    /// <param name="visual">A visual of <see cref="DeclaringType"/>.</param>
    /// <param name="value">The new property value.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="visual"/> is <see langword="null"/>, or <paramref name="value"/> is <see langword="null"/> and
    /// <see cref="AcceptsNull"/> is <see langword="false"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is not of <see cref="PropertyType"/>.</exception>
    /// <exception cref="InvalidCastException"><paramref name="visual"/> is not of <see cref="DeclaringType"/>.</exception>
    /// <remarks>The control can refuse the value with an exception of its own, as its property setter does.</remarks>
    public abstract void SetValue(Visual visual, object? value);
}

/// <summary>
/// Describes an editable property of a visual with typed accessors, which read and write a value type without boxing.
/// </summary>
/// <typeparam name="T">The property type.</typeparam>
[Experimental(DesignerDiagnostics.ExperimentalId)]
public abstract class DesignerProperty<T> : DesignerProperty
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DesignerProperty{T}"/> class.
    /// </summary>
    /// <param name="name">The CLR property name.</param>
    /// <param name="declaringType">The visual type that declares the property.</param>
    /// <param name="acceptsNull">Whether the property accepts <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="name"/> or <paramref name="declaringType"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty, <paramref name="declaringType"/> is not a visual type, or
    /// <paramref name="acceptsNull"/> is <see langword="true"/> for a non-nullable value type.
    /// </exception>
    protected DesignerProperty(string name, Type declaringType, bool acceptsNull)
        : base(name, typeof(T), declaringType, acceptsNull)
    {
        if (acceptsNull && default(T) is not null)
        {
            throw new ArgumentException($"A property of the value type {typeof(T)} cannot accept null.", nameof(acceptsNull));
        }
    }

    /// <inheritdoc />
    public sealed override object? GetValue(Visual visual)
    {
        ArgumentNullException.ThrowIfNull(visual);
        return GetTypedValue(visual);
    }

    /// <inheritdoc />
    public sealed override void SetValue(Visual visual, object? value)
    {
        ArgumentNullException.ThrowIfNull(visual);
        if (value is T typed)
        {
            SetTypedValue(visual, typed);
            return;
        }

        if (value is not null)
        {
            throw new ArgumentException($"Property '{Name}' expects a value of type {typeof(T)}, not {value.GetType()}.", nameof(value));
        }

        if (!AcceptsNull)
        {
            throw new ArgumentNullException(nameof(value), $"Property '{Name}' of type {typeof(T)} does not accept null.");
        }

        SetTypedValue(visual, default!);
    }

    /// <summary>
    /// Reads the property from a visual.
    /// </summary>
    /// <param name="visual">A visual of <see cref="DesignerProperty.DeclaringType"/>.</param>
    /// <returns>The current property value.</returns>
    /// <exception cref="InvalidCastException">
    /// <paramref name="visual"/> is not of <see cref="DesignerProperty.DeclaringType"/>.
    /// </exception>
    public abstract T GetTypedValue(Visual visual);

    /// <summary>
    /// Writes the property on a visual.
    /// </summary>
    /// <param name="visual">A visual of <see cref="DesignerProperty.DeclaringType"/>.</param>
    /// <param name="value">The new property value.</param>
    /// <exception cref="InvalidCastException">
    /// <paramref name="visual"/> is not of <see cref="DesignerProperty.DeclaringType"/>.
    /// </exception>
    public abstract void SetTypedValue(Visual visual, T value);
}
