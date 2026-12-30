namespace KrakenMare;
internal static class SlowSink
{
    // About 49% displacement in Titan gravity. Use less resistance when
    // swimming up or jetting out, while allowing quick entry deceleration.
    internal static float Vertical(float v, float gravity) =>
        -.49f*gravity - (v<0 ? 3.16f : 1.45f)*v;
}
