// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Terminal.UI.Threading;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// A dependency without a value: whatever has tracked the trigger runs again after it is raised.
/// </summary>
/// <remarks>
/// <para>
/// Use a trigger for a change that no bindable property holds, such as a cache that a control fills on its own. Call
/// <see cref="Track"/> in the phase that depends on it, for example in <c>MeasureCore</c>, and <see cref="Raise"/> where it changes.
/// </para>
/// <para>
/// A trigger that is raised during a layout repeats the layout when the phase that has tracked it has already run. Raise it only
/// for a real change, otherwise the layout does not settle.
/// </para>
/// </remarks>
public sealed class LayoutTrigger : DispatcherObject
{
    private static readonly BindingAccessor<string?> Accessor = new("Raised", static trigger => ((LayoutTrigger)trigger).Name, setter: null);

    /// <summary>
    /// Initializes a new instance of the <see cref="LayoutTrigger"/> class.
    /// </summary>
    /// <param name="name">The name of the trigger for diagnostics. If not specified, the name of the member that creates it.</param>
    public LayoutTrigger([CallerMemberName] string? name = null)
    {
        Name = name;
    }

    /// <summary>
    /// Gets the name of the trigger.
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// Makes the running phase depend on this trigger.
    /// </summary>
    /// <exception cref="InvalidOperationException">A running app on another thread depends on this trigger.</exception>
    public void Track() => BindingManager.Current.RegisterRead(this, Accessor);

    /// <summary>
    /// Runs again what depends on this trigger.
    /// </summary>
    /// <exception cref="InvalidOperationException">A running app on another thread depends on this trigger.</exception>
    public void Raise() => BindingManager.Current.NotifyValueChanged(this, Accessor);
}
