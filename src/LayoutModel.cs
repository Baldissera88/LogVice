namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // What the window shows: the diagnosis (the card, the problem list and the tab "This problem") or the lines alone.
    // There is one layout. The Layout policy and --layout keep working: they decide between these two.
    public sealed class ViewMode
    {
        public const string PolicyValue = "Layout";
        public const string Lines = "lines", Answer = "answer";

        // The card and the problem list show.
        public bool Diagnosis;
        // A policy or --layout fixes it, so the setting is not offered.
        public bool Fixed;

        // "lines", "answer" or null for a value that is missing, empty or not known.
        // Classic and Lines mean lines only; New and Answer mean the diagnosis is always on.
        public static string Norm(string s)
        {
            if (s == null) return null;
            s = s.Trim();
            if (string.Equals(s, "classic", StringComparison.OrdinalIgnoreCase) || string.Equals(s, Lines, StringComparison.OrdinalIgnoreCase)) return Lines;
            if (string.Equals(s, "new", StringComparison.OrdinalIgnoreCase) || string.Equals(s, Answer, StringComparison.OrdinalIgnoreCase)) return Answer;
            return null;
        }

        public static string FromPolicy(IRegSource reg)
        {
            if (reg == null) return null;
            try { return Norm(reg.Value(UpdateGate.PolicyKey, PolicyValue)); }
            catch (Exception) { return null; }
        }

        // Precedence: the policy, then --layout, then the person's choice (the setting StoryOn: "0" is off, anything else on).
        // In a screenshot --layout wins over the policy.
        public static ViewMode Resolve(string policy, string pref, string cli, bool shot)
        {
            ViewMode m = new ViewMode();
            string p = Norm(policy), c = Norm(cli);
            if (shot && c != null) { m.Diagnosis = c == Answer; m.Fixed = true; return m; }
            if (p != null) { m.Diagnosis = p == Answer; m.Fixed = true; return m; }
            if (c != null) { m.Diagnosis = c == Answer; m.Fixed = true; return m; }
            m.Diagnosis = pref == null || pref.Trim() != "0";
            return m;
        }
    }

    // How narrow the window is. Widths are client widths in pixels; scale is the DPI scale (1 at 100 %).
    public static class Narrow
    {
        public static float Fix(float scale)
        {
            return scale <= 0 ? 1f : scale;
        }

        // Under 1100 px at 100 %: the problem list becomes a selector row and the card shows its first step.
        public static bool Is(int width, float scale)
        {
            return width < Math.Round(1100 * Fix(scale));
        }

        // Under 760 px at 100 %: the version chip hides and Live is an icon.
        public static bool Tiny(int width, float scale)
        {
            return width < Math.Round(760 * Fix(scale));
        }

        // The problem list is 300 px at 100 %, and is dragged between 240 and 420. It never takes more than 40 % of the width.
        public static int ProblemsWidth(int saved, int width, float scale)
        {
            scale = Fix(scale);
            int min = (int)Math.Round(240 * scale), max = (int)Math.Round(420 * scale);
            int w = saved > 0 ? saved : (int)Math.Round(300 * scale);
            max = Math.Min(max, Math.Max(min, width * 40 / 100));
            return Math.Max(min, Math.Min(max, w));
        }
    }

    // The sizes of the card.
    public static class CardRules
    {
        // At most 40 % of the height that is left under the top bar.
        public static int MaxHeight(int contentHeight)
        {
            return Math.Max(0, contentHeight * 40 / 100);
        }

        // The card is folded when the person folded it (saved "1"), unfolded when they unfolded it ("0"), else folded only
        // when there is nothing wrong.
        public static bool Folded(string saved, bool problems)
        {
            if (saved == "1") return true;
            if (saved == "0") return false;
            return !problems;
        }
    }

    // What the pill in the top bar says about the open logs.
    public static class LogsPill
    {
        public const string ThisPc = "This PC";

        // "9 logs . CONTOSO-LT0417", "Reading 3 of 9 logs...", "Comparing A with B" or "No logs open".
        public static string For(bool demo, string demoComputer, string[] paths, string computer, string compareA, string compareB, int readDone, int readTotal)
        {
            if (compareA != null) return "Comparing " + compareA + " with " + (compareB ?? "");
            if (readTotal > 0) return "Reading " + readDone.ToString(CultureInfo.InvariantCulture) + " of " + readTotal.ToString(CultureInfo.InvariantCulture) + (readTotal == 1 ? " log" : " logs") + "\u2026";
            if (paths == null || paths.Length == 0) return "No logs open";
            string where = demo ? (demoComputer ?? "") : string.IsNullOrEmpty(computer) ? ThisPc : computer;
            string what = paths.Length == 1 ? NameOf(paths[0]) : paths.Length.ToString(CultureInfo.InvariantCulture) + " logs";
            return where.Length > 0 ? what + " \u00B7 " + where : what;
        }

        // The pill can be clicked when logs are open or being read.
        public static bool Clickable(string[] paths, int readTotal)
        {
            return readTotal > 0 || (paths != null && paths.Length > 0);
        }

        static int LastSlash(string p)
        {
            return p.LastIndexOfAny(new char[] { '\\', '/' });
        }

        public static string NameOf(string p)
        {
            p = p ?? "";
            if (EventLogs.IsChannel(p))
            {
                string c, ch;
                EventLogs.Split(p, out c, out ch);
                return EventLogs.Short(ch ?? p);
            }
            int i = LastSlash(p);
            return i < 0 ? p : p.Substring(i + 1);
        }

        public static string DirOf(string p)
        {
            p = p ?? "";
            int i = LastSlash(p);
            return i <= 0 ? "" : p.Substring(0, i);
        }
    }

    // The panes F6 and Shift+F6 go through, in order.
    public enum Pane
    {
        TopBar = 0, Card = 1, Problems = 2, Tabs = 3, Lines = 4, Explanation = 5
    }

    public static class PaneOrder
    {
        public static readonly Pane[] All = { Pane.TopBar, Pane.Card, Pane.Problems, Pane.Tabs, Pane.Lines, Pane.Explanation };

        // The next pane that is there, in the direction (1 or -1). Wraps. The current one when no other is there.
        public static Pane Next(Pane current, int dir, Func<Pane, bool> available)
        {
            int n = All.Length;
            int at = Array.IndexOf(All, current);
            if (at < 0) at = 0;
            int step = dir < 0 ? -1 : 1;
            for (int k = 1; k <= n; k++)
            {
                Pane p = All[((at + step * k) % n + n) % n];
                if (p != current && (available == null || available(p))) return p;
            }
            return current;
        }
    }

    // The labels of the three tabs.
    public static class TabText
    {
        public static string[] Labels(bool diagnosis, bool problemTab, int problem, int errors, int all)
        {
            List<string> l = new List<string>();
            if (diagnosis && problemTab) l.Add("This problem " + problem.ToString("N0", CultureInfo.CurrentCulture));
            l.Add("Errors " + errors.ToString("N0", CultureInfo.CurrentCulture));
            l.Add("All " + all.ToString("N0", CultureInfo.CurrentCulture));
            return l.ToArray();
        }

        // The tab (0 This problem, 1 Errors, 2 All) at a place of the strip, which has no first tab when the problem tab is hidden.
        public static int TabAt(int index, bool problemTab)
        {
            return problemTab ? index : index + 1;
        }
    }

    // seam: the layout picker of the settings dialog still reads these. C removes the picker, and then this class.
    public static class LayoutChoice
    {
        public const string Classic = "classic", New = "new";
        public const string PrefKey = "Layout";
        public const string PolicyValue = "Layout";
        public const string PolicyKey = UpdateGate.PolicyKey;

        // "classic" / "new" / null (missing, empty or not known).
        public static string FromPolicy(IRegSource reg)
        {
            if (reg == null) return null;
            try { return Norm(reg.Value(PolicyKey, PolicyValue)); }
            catch (Exception) { return null; }
        }

        static string Norm(string s)
        {
            if (s == null) return null;
            s = s.Trim();
            if (string.Equals(s, Classic, StringComparison.OrdinalIgnoreCase)) return Classic;
            if (string.Equals(s, New, StringComparison.OrdinalIgnoreCase)) return New;
            return null;
        }

        // Screenshots (--shot with --layout) win; then the policy; then --layout for this run; then the saved choice; else classic.
        public static string Resolve(string policy, string pref, string cli, bool shot)
        {
            string c = Norm(cli);
            if (shot && c != null) return c;
            string p = Norm(policy);
            if (p != null) return p;
            if (c != null) return c;
            return Norm(pref) ?? Classic;
        }

        // The layout to switch to after the saved choice changed (a reset), or null when the window already shows it.
        public static string Picked(string now, string saved)
        {
            string want = Norm(saved) ?? Classic;
            return want == (Norm(now) ?? Classic) ? null : want;
        }

        public static bool CanSwitch(string policy)
        {
            return Norm(policy) == null;
        }

        public static string Normalized(string s)
        {
            return Norm(s);
        }
    }
}
