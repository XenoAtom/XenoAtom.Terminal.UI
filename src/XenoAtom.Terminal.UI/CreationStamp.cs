// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Threading;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Tells whether an element was created before or after a tracking scope started.
/// </summary>
/// <remarks>
/// A run depends on the elements that existed before it, but not on those it creates: a factory that depended on its own controls
/// would build them again at their first change, and they would lose their state.
/// </remarks>
internal readonly struct CreationStamp : IEquatable<CreationStamp>
{
    private static long _last;

    private readonly long _value;

    private CreationStamp(long value) => _value = value;

    /// <summary>Gets the stamp of an element that is being created.</summary>
    public static CreationStamp Next() => new(Interlocked.Increment(ref _last));

    /// <summary>Gets the stamp of the last element created so far.</summary>
    public static CreationStamp Last => new(Volatile.Read(ref _last));

    /// <summary>Gets a value indicating whether the element of this stamp was created after another one.</summary>
    public bool IsAfter(CreationStamp other) => _value > other._value;

    /// <summary>All stamps are equal: a record compares its fields, and must not differ from another by its creation.</summary>
    public bool Equals(CreationStamp other) => true;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is CreationStamp;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}

/// <summary>
/// An element that knows when it was created.
/// </summary>
internal interface ICreationStamped
{
    /// <summary>Gets the creation stamp of this element.</summary>
    CreationStamp Created { get; }
}
