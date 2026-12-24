// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Runs a fullscreen app frame by frame until it is idle, and reads what it shows.
/// </summary>
internal sealed class LayoutTestApp : IDisposable
{
    private const int MaxFrames = 30;

    public LayoutTestApp(Visual root, int width = 40, int height = 10)
    {
        Driver = new TerminalAppTestDriver(root, TerminalHostKind.Fullscreen, new TerminalSize(width, height));
        try
        {
            Settle();
        }
        catch
        {
            // The app is attached to the dispatcher of this thread: the next test could not start one.
            Driver.Dispose();
            throw;
        }
    }

    public TerminalAppTestDriver Driver { get; }

    public TerminalApp App => Driver.App;

    /// <summary>Gets the text of the last frame, one line per row.</summary>
    public string Screen => App.LastRenderBuffer!.GetText();

    /// <summary>Gets the text of a row of the last frame, without the spaces at its end.</summary>
    public string Row(int y) => App.LastRenderBuffer!.GetLine(y).TrimEnd();

    /// <summary>Runs one tick.</summary>
    /// <returns><see langword="true"/> when it drew a frame.</returns>
    public bool Tick()
    {
        var before = App.FrameIndex;
        Driver.Tick();
        return App.FrameIndex != before;
    }

    /// <summary>Runs until a tick draws nothing.</summary>
    /// <returns>The number of frames drawn.</returns>
    public int Settle()
    {
        for (var frames = 0; frames < MaxFrames; frames++)
        {
            if (!Tick())
            {
                return frames;
            }
        }

        Assert.Fail($"The app still draws after {MaxFrames} frames.");
        return MaxFrames;
    }

    /// <summary>Runs every update, preparation of children, measure and arrange again, then settles.</summary>
    public void LayOutFromScratch()
    {
        foreach (var visual in App.Root.EnumerateVisualsDepthFirst().ToArray())
        {
            visual.MarkDynamicUpdateDirty();
            visual.MarkPrepareChildrenDirty();
        }

        App.RequestFullRender();
        Settle();
    }

    /// <summary>Arranges every visual again without measuring any, then settles.</summary>
    public void ArrangeAgain()
    {
        foreach (var visual in App.Root.EnumerateVisualsDepthFirst().ToArray())
        {
            visual.MarkArrangeDirtyLocal();
        }

        App.RequestFullRender();
        Settle();
    }

    /// <summary>Gets the type and the bounds of every visual, in tree order.</summary>
    public string[] GetLayout()
        => App.Root.EnumerateVisualsDepthFirst().Select(static visual => $"{visual.GetType().Name} {Describe(visual.Bounds)}").ToArray();

    public void Resize(int width, int height)
    {
        Driver.Backend.SetSize(new TerminalSize(width, height), raiseEvent: true);
        Settle();
    }

    public void SendKey(TerminalKey key)
    {
        Driver.Backend.PushEvent(new TerminalKeyEvent { Key = key });
        Settle();
    }

    public void SendMouse(TerminalMouseKind kind, int x, int y, TerminalMouseButton button = TerminalMouseButton.Left, int wheelDelta = 0)
    {
        Driver.Backend.PushEvent(new TerminalMouseEvent { Kind = kind, Button = button, X = x, Y = y, WheelDelta = wheelDelta });
        Settle();
    }

    public void Dispose() => Driver.Dispose();

    private static string Describe(Rectangle bounds) => $"{bounds.X},{bounds.Y} {bounds.Width}x{bounds.Height}";
}
