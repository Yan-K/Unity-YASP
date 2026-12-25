namespace YanK.Yasp.Editor
{
    // What the Set Radius button of a hint does.
    internal static class RadiusFix
    {
        // CurveIsZero: the curve is 0 everywhere, so no radius helps while it is on.
        public static void Apply(YaspChain chain, float suggested, bool curveIsZero)
        {
            if (chain == null) return;
            YaspTool.Write(chain, "settings.radius.value", suggested);
            if (curveIsZero) YaspTool.Write(chain, "settings.radius.useCurve", false);
        }
    }
}
