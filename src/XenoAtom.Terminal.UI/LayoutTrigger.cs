// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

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
/// A trigger is a part of its owner, as a bindable property is. It belongs to the same thread.
/// </para>
/// <para>
/// A trigger that is raised during a layout repeats the layout when the phase that has tracked it has already run. Raise it only
/// for a real change, otherwise the layout does not settle.
/// </para>
/// </remarks>
public sealed class LayoutTrigger
{
    private readonly DispatcherObject _owner;

    // One for each trigger: it tells the triggers of an owner apart.
    private readonly BindingAccessor<string> _accessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="LayoutTrigger"/> class.
    /// </summary>
    /// <param name="owner">The object whose state the trigger stands for, such as the control that holds it.</param>
    /// <param name="name">The name of the trigger for diagnostics.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    public LayoutTrigger(DispatcherObject owner, string name)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(name);
        _owner = owner;
        _accessor = new BindingAccessor<string>(name, _ => name, setter: null);
    }

    /// <summary>
    /// Gets the name of the trigger.
    /// </summary>
    public string Name => _accessor.Name;

    /// <summary>
    /// Makes the running phase depend on this trigger.
    /// </summary>
    /// <exception cref="InvalidOperationException">The owner belongs to a running app on another thread.</exception>
    public void Track() => BindingManager.Current.RegisterRead(_owner, _accessor);

    /// <summary>
    /// Runs again what depends on this trigger.
    /// </summary>
    /// <exception cref="InvalidOperationException">The owner belongs to a running app on another thread.</exception>
    public void Raise() => BindingManager.Current.NotifyValueChanged(_owner, _accessor);
}
