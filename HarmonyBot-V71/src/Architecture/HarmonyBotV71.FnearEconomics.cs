using System;

namespace cAlgo.Robots
{
    public partial class HarmonyBotV71
    {
        internal static double V73FnearNetRr(bool buy, double entry, double stop, double target, double cost)
        {
            double risk = buy ? entry - stop : stop - entry;
            double reward = buy ? target - entry : entry - target;
            if (!double.IsFinite(risk) || !double.IsFinite(reward) || !double.IsFinite(cost) ||
                risk <= 0 || reward <= 0 || cost < 0) return double.NaN;
            return (reward - cost) / (risk + cost);
        }
    }
}
