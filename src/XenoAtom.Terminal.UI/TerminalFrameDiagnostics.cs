// Prototype: shape of a read-only snapshot for an app-owned diagnostics consumer.
using XenoAtom.Terminal.UI.Geometry;

namespace XenoAtom.Terminal.UI;

/// <summary>Frame diagnostics and the built-in overlay's current painted bounds. Timings use Stopwatch ticks.</summary>
public readonly record struct TerminalFrameDiagnostics(
    double Fps, long Frame, long MeasureTicks, long ArrangeTicks, long RenderTicks, long HostTicks,
    int Cells, int Characters, int MeasureCacheHits, int ArrangeCacheHits, int ClipSkips,
    bool NativeOverlayVisible, Rectangle NativeOverlayBounds);
