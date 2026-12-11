using System;
using static cAlgo.Robots.HarmonyBotV71;

static void Check(bool pass, string name)
{
    if (!pass) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

double buy = V73FnearNetRr(true, 100.5, 99, 105, .5);
double sell = V73FnearNetRr(false, 99.5, 101, 95, .5);
Check(buy == 2 && sell == 2, "mirrored executable boundary including both cost legs");
Check(V73FnearNetRr(true, 100.51, 99, 105, .5) < 2, "ask drift rejects long");
Check(V73FnearNetRr(false, 99.49, 101, 95, .5) < 2, "bid drift rejects short");
Check(double.IsNaN(V73FnearNetRr(true, 99, 99, 105, .5)), "zero risk rejects");
Check(double.IsNaN(V73FnearNetRr(false, 94, 101, 95, .5)), "target already crossed rejects");
Check(double.IsNaN(V73FnearNetRr(true, 100.5, 99, 105, double.NaN)), "invalid cost rejects");
