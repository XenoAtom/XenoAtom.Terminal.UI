// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Terminal.UI.Design;

/// <summary>
/// The kind of a <see cref="DesignerChildSlot"/>.
/// </summary>
[Experimental(DesignerDiagnostics.ExperimentalId)]
public enum DesignerChildSlotKind
{
    /// <summary>
    /// The slot holds at most one child, read with <see cref="DesignerChildSlot.GetChild"/> and replaced or cleared
    /// with <see cref="DesignerChildSlot.SetChild"/>.
    /// </summary>
    Single,

    /// <summary>
    /// The slot holds an ordered list of children, edited through <see cref="DesignerChildSlot.GetChildren"/>.
    /// </summary>
    Collection,
}

/// <summary>
/// Describes a place of a visual that holds child visuals an authoring tool composes: one child (such as
/// <c>Content</c>) or a list of children (such as <c>Children</c>).
/// </summary>
/// <remarks>
/// A descriptor is shared by every control that inherits the slot. A child must not already have a parent: detach it
/// from its current slot before placing it in another one.
/// </remarks>
[Experimental(DesignerDiagnostics.ExperimentalId)]
public sealed class DesignerChildSlot
{
    private readonly Func<Visual, Visual?>? _getChild;
    private readonly Action<Visual, Visual?>? _setChild;
    private readonly Func<Visual, IList<Visual>>? _getChildren;

    /// <summary>
    /// Initializes a slot that holds at most one child.
    /// </summary>
    /// <param name="name">The CLR property name of the slot.</param>
    /// <param name="declaringType">The visual type that declares the slot.</param>
    /// <param name="getChild">Reads the child of a visual of <paramref name="declaringType"/>.</param>
    /// <param name="setChild">Replaces or clears the child of a visual of <paramref name="declaringType"/>.</param>
    /// <param name="acceptsNull">Whether the slot can be cleared by setting <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty, or <paramref name="declaringType"/> is not a visual type.
    /// </exception>
    public DesignerChildSlot(string name, Type declaringType, Func<Visual, Visual?> getChild, Action<Visual, Visual?> setChild, bool acceptsNull)
        : this(name, declaringType, DesignerChildSlotKind.Single, acceptsNull)
    {
        ArgumentNullException.ThrowIfNull(getChild);
        ArgumentNullException.ThrowIfNull(setChild);
        _getChild = getChild;
        _setChild = setChild;
    }

    /// <summary>
    /// Initializes a slot that holds a list of children.
    /// </summary>
    /// <param name="name">The CLR property name of the slot.</param>
    /// <param name="declaringType">The visual type that declares the slot.</param>
    /// <param name="getChildren">Returns the live list of children of a visual of <paramref name="declaringType"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty, or <paramref name="declaringType"/> is not a visual type.
    /// </exception>
    public DesignerChildSlot(string name, Type declaringType, Func<Visual, IList<Visual>> getChildren)
        : this(name, declaringType, DesignerChildSlotKind.Collection, acceptsNull: false)
    {
        ArgumentNullException.ThrowIfNull(getChildren);
        _getChildren = getChildren;
    }

    private DesignerChildSlot(string name, Type declaringType, DesignerChildSlotKind kind, bool acceptsNull)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(declaringType);
        if (!typeof(Visual).IsAssignableFrom(declaringType))
        {
            throw new ArgumentException($"The declaring type {declaringType} is not a visual.", nameof(declaringType));
        }

        Name = name;
        DeclaringType = declaringType;
        Kind = kind;
        AcceptsNull = acceptsNull;
    }

    /// <summary>
    /// Gets the CLR property name of the slot.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the visual type that declares the slot. The slot accepts this type and the types derived from it.
    /// </summary>
    public Type DeclaringType { get; }

    /// <summary>
    /// Gets whether the slot holds one child or a list of children.
    /// </summary>
    public DesignerChildSlotKind Kind { get; }

    /// <summary>
    /// Gets a value indicating whether a <see cref="DesignerChildSlotKind.Single"/> slot can be cleared by setting
    /// <see langword="null"/>. Always <see langword="false"/> for a collection slot, whose list is cleared instead.
    /// </summary>
    public bool AcceptsNull { get; }

    /// <summary>
    /// Reads the child of a <see cref="DesignerChildSlotKind.Single"/> slot.
    /// </summary>
    /// <param name="visual">A visual of <see cref="DeclaringType"/>.</param>
    /// <returns>The current child, or <see langword="null"/> when the slot is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="visual"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The slot is a collection slot.</exception>
    /// <exception cref="InvalidCastException"><paramref name="visual"/> is not of <see cref="DeclaringType"/>.</exception>
    public Visual? GetChild(Visual visual)
    {
        ArgumentNullException.ThrowIfNull(visual);
        return (_getChild ?? throw NotSingle())(visual);
    }

    /// <summary>
    /// Replaces or clears the child of a <see cref="DesignerChildSlotKind.Single"/> slot.
    /// </summary>
    /// <param name="visual">A visual of <see cref="DeclaringType"/>.</param>
    /// <param name="child">The new child, or <see langword="null"/> to clear the slot.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="visual"/> is <see langword="null"/>, or <paramref name="child"/> is <see langword="null"/> and
    /// <see cref="AcceptsNull"/> is <see langword="false"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The slot is a collection slot, or <paramref name="child"/> already has a parent or is an ancestor of
    /// <paramref name="visual"/>. The current child then stays in place.
    /// </exception>
    /// <exception cref="InvalidCastException"><paramref name="visual"/> is not of <see cref="DeclaringType"/>.</exception>
    public void SetChild(Visual visual, Visual? child)
    {
        ArgumentNullException.ThrowIfNull(visual);
        var setChild = _setChild ?? throw NotSingle();
        if (child is null)
        {
            if (!AcceptsNull)
            {
                throw new ArgumentNullException(nameof(child), $"The slot '{Name}' cannot be cleared.");
            }
        }
        else if (!ReferenceEquals(_getChild!(visual), child))
        {
            // Checked here and not only by the control: a control that attaches the child itself, later, would
            // otherwise accept it now and fail once the current child is gone.
            visual.VerifyCanAttachChild(child);
        }

        setChild(visual, child);
    }

    /// <summary>
    /// Returns the live list of children of a <see cref="DesignerChildSlotKind.Collection"/> slot: adding, inserting,
    /// removing or replacing an item attaches and detaches the children.
    /// </summary>
    /// <param name="visual">A visual of <see cref="DeclaringType"/>.</param>
    /// <returns>The list of children.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="visual"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The slot is a single-child slot.</exception>
    /// <exception cref="InvalidCastException"><paramref name="visual"/> is not of <see cref="DeclaringType"/>.</exception>
    public IList<Visual> GetChildren(Visual visual)
    {
        ArgumentNullException.ThrowIfNull(visual);
        return (_getChildren ?? throw new InvalidOperationException($"The slot '{Name}' holds a single child: use GetChild and SetChild."))(visual);
    }

    private InvalidOperationException NotSingle() => new($"The slot '{Name}' holds a list of children: use GetChildren.");
}
