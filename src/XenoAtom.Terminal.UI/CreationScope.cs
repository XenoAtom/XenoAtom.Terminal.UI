// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Identifies a tracking scope that has created elements.
/// </summary>
/// <remarks>
/// A run does not depend on what it creates: a factory that depended on its own controls would build them again at their first
/// change, and they would lose their state.
/// </remarks>
internal readonly struct CreationScope : IEquatable<CreationScope>
{
    private static long _lastId;

    private readonly long _id;

    private CreationScope(long id) => _id = id;

    /// <summary>Gets the running scope of the calling thread, or no scope when nothing is tracked.</summary>
    public static CreationScope Current => BindingManager.Current.GetCreationScope();

    /// <summary>Gets a value indicating whether this is no scope.</summary>
    public bool IsNone => _id == 0;

    /// <summary>Creates a scope that differs from all others.</summary>
    public static CreationScope Create() => new(Interlocked.Increment(ref _lastId));

    /// <summary>Gets a value indicating whether an element was created in this scope.</summary>
    public bool HasCreated(object element) => _id != 0 && element is ITrackedElement tracked && tracked.CreatedIn._id == _id;

    /// <summary>All scopes are equal: a record compares its fields, and must not differ from another by where it was created.</summary>
    public bool Equals(CreationScope other) => true;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is CreationScope;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}
