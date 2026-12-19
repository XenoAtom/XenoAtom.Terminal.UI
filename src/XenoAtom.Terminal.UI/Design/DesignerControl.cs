// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Terminal.UI.Design;

/// <summary>
/// Describes a visual type for an authoring tool: how to create it, its editable properties and its child slots.
/// </summary>
/// <remarks>
/// <see cref="DesignerControlCatalog"/> provides the descriptors of the built-in controls. Create a descriptor of your
/// own for a control it does not cover, and keep it in a lookup of your application.
/// </remarks>
[Experimental(DesignerDiagnostics.ExperimentalId)]
public sealed class DesignerControl
{
    private readonly DesignerProperty[] _properties;
    private readonly DesignerChildSlot[] _slots;
    private readonly Func<Visual>? _create;

    /// <summary>
    /// Initializes a new instance of the <see cref="DesignerControl"/> class.
    /// </summary>
    /// <param name="visualType">The visual type described. A generic control is described closed over its type arguments.</param>
    /// <param name="create">Creates a default instance of <paramref name="visualType"/>, or <see langword="null"/> when the type needs arguments.</param>
    /// <param name="properties">The editable properties, inherited ones included.</param>
    /// <param name="slots">The child slots, inherited ones included.</param>
    /// <param name="defaultSlot">The slot of <paramref name="slots"/> that receives a child by default, if any.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="visualType"/>, <paramref name="properties"/> or <paramref name="slots"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="visualType"/> is not a closed visual type, a property or a slot is <see langword="null"/> or does not
    /// apply to <paramref name="visualType"/>, two properties or two slots have the same name, or
    /// <paramref name="defaultSlot"/> is not one of <paramref name="slots"/>.
    /// </exception>
    public DesignerControl(Type visualType, Func<Visual>? create, IEnumerable<DesignerProperty> properties, IEnumerable<DesignerChildSlot> slots, DesignerChildSlot? defaultSlot)
    {
        ArgumentNullException.ThrowIfNull(visualType);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(slots);
        if (!typeof(Visual).IsAssignableFrom(visualType) || visualType.ContainsGenericParameters)
        {
            throw new ArgumentException($"The type {visualType} is not a visual, or is an open generic type.", nameof(visualType));
        }

        _properties = [.. properties];
        _slots = [.. slots];

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in _properties)
        {
            if (property is null || !property.DeclaringType.IsAssignableFrom(visualType) || !names.Add(property.Name))
            {
                throw new ArgumentException($"The property '{property?.Name}' is null, a duplicate, or does not apply to {visualType}.", nameof(properties));
            }
        }

        names.Clear();
        foreach (var slot in _slots)
        {
            if (slot is null || !slot.DeclaringType.IsAssignableFrom(visualType) || !names.Add(slot.Name))
            {
                throw new ArgumentException($"The slot '{slot?.Name}' is null, a duplicate, or does not apply to {visualType}.", nameof(slots));
            }
        }

        if (defaultSlot is not null && Array.IndexOf(_slots, defaultSlot) < 0)
        {
            throw new ArgumentException($"The default slot '{defaultSlot.Name}' is not one of the slots.", nameof(defaultSlot));
        }

        VisualType = visualType;
        _create = create;
        Properties = Array.AsReadOnly(_properties);
        Slots = Array.AsReadOnly(_slots);
        DefaultSlot = defaultSlot;
    }

    /// <summary>
    /// Gets the visual type described.
    /// </summary>
    public Type VisualType { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Create"/> can create a default instance: <see langword="false"/> for
    /// a type that is abstract or needs arguments.
    /// </summary>
    public bool CanCreate => _create is not null;

    /// <summary>
    /// Gets the editable properties, inherited ones included.
    /// </summary>
    public IReadOnlyList<DesignerProperty> Properties { get; }

    /// <summary>
    /// Gets the child slots, inherited ones included.
    /// </summary>
    public IReadOnlyList<DesignerChildSlot> Slots { get; }

    /// <summary>
    /// Gets the slot that receives a child by default: <c>Children</c> when the control has it, otherwise
    /// <c>Content</c>, or <see langword="null"/> when the control has neither.
    /// </summary>
    public DesignerChildSlot? DefaultSlot { get; }

    /// <summary>
    /// Creates a default instance of <see cref="VisualType"/>.
    /// </summary>
    /// <returns>A new visual.</returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="CanCreate"/> is <see langword="false"/>, or the factory of the descriptor did not return an instance
    /// of <see cref="VisualType"/>.
    /// </exception>
    public Visual Create()
    {
        if (_create is null)
        {
            throw new InvalidOperationException($"{VisualType} cannot be created without arguments.");
        }

        var visual = _create();
        if (!VisualType.IsInstanceOfType(visual))
        {
            throw new InvalidOperationException($"The factory of {VisualType} returned {visual?.GetType().ToString() ?? "null"}.");
        }

        return visual;
    }

    /// <summary>
    /// Finds an editable property by name.
    /// </summary>
    /// <param name="name">The CLR property name.</param>
    /// <returns>The property, or <see langword="null"/> when the control has no editable property of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public DesignerProperty? FindProperty(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var property in _properties)
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                return property;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds a child slot by name.
    /// </summary>
    /// <param name="name">The CLR property name of the slot.</param>
    /// <returns>The slot, or <see langword="null"/> when the control has no slot of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public DesignerChildSlot? FindSlot(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var slot in _slots)
        {
            if (string.Equals(slot.Name, name, StringComparison.Ordinal))
            {
                return slot;
            }
        }

        return null;
    }
}
