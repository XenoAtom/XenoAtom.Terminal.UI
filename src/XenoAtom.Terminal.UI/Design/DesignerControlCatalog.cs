// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Terminal.UI.Design;

/// <summary>
/// Provides the authoring metadata of the built-in controls, generated at build time without reflection.
/// </summary>
/// <remarks>
/// <para>
/// The catalog describes <see cref="Visual"/>, every public control of <c>XenoAtom.Terminal.UI.Controls</c> that is not
/// abstract, and the closed generic controls registered in the library (such as <c>NumberBox&lt;int&gt;</c>). A generic
/// control closed over other type arguments is not described: create a <see cref="DesignerControl"/> for it.
/// </para>
/// <para>
/// Descriptors are created on first use and are immutable. Reading the catalog is thread-safe; the accessors of a
/// descriptor touch a visual and follow its thread affinity. Using the catalog keeps every described control in a
/// trimmed application.
/// </para>
/// </remarks>
[Experimental(DesignerDiagnostics.ExperimentalId)]
public static partial class DesignerControlCatalog
{
    /// <summary>
    /// Gets the descriptors of all described controls, ordered by the full name of their type.
    /// </summary>
    public static IReadOnlyList<DesignerControl> Controls => GetGeneratedControls();

    /// <summary>
    /// Finds the descriptor of a visual type.
    /// </summary>
    /// <param name="type">The exact visual type to look up; a base type or a derived type does not match.</param>
    /// <returns>The descriptor, or <see langword="null"/> when the catalog does not describe the type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public static DesignerControl? Find(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return FindGenerated(type);
    }

    private static partial IReadOnlyList<DesignerControl> GetGeneratedControls();

    private static partial DesignerControl? FindGenerated(Type type);
}
