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
Check(V73FnearTickTerminal(true, true, false, true, true) == "TIME_EXPIRE", "deadline precedes session and price");
Check(V73FnearTickTerminal(true, false, false, true, true) == "SESSION_EXPIRE", "session boundary precedes price");
Check(V73FnearTickTerminal(true, false, true, true, true) == "SL_FIRST", "loss-side tie break");
Check(V73FnearTickTerminal(true, false, true, false, true) == "TP_FIRST", "target on eligible observation");
Check(V73FnearTickTerminal(false, true, false, true, true) == "RUNTIME_DIVERGENCE", "invalid quote fails before pricing");
var session = new SessionFixture();
static DateTime Utc(int month, int day, int hour, int minute)
    => new DateTime(2020, month, day, hour, minute, 0, DateTimeKind.Utc);
Check(!session.Open(Utc(7, 14, 6, 59)) && session.Open(Utc(7, 14, 7, 0)), "summer London boundary");
Check(session.Open(Utc(3, 13, 8, 0)) && !session.Open(Utc(3, 13, 7, 59)), "DST mismatch London boundary");
Check(session.Open(Utc(3, 13, 20, 59)) && !session.Open(Utc(3, 13, 21, 0)), "DST mismatch New York boundary");
Check(session.Open(Utc(1, 14, 21, 59)) && !session.Open(Utc(1, 14, 22, 0)), "winter New York boundary");
