namespace LogVice
{
    using System;
    using System.Collections.Generic;

    // One detection rule of an Intune app, in words. Only fields that the log shows are used.
    public sealed class DetectionRule
    {
        // "file", "registry", "msi" or "script". The numbers of DetectionType are not translated.
        public string Kind = "";
        // "file notes.exe in C:\Program Files\Northwind\Notes"
        public string Text = "";
        // For an MSI rule: the product code, upper case with braces.
        public string ProductCode = "";
    }

    // Reads detection details from the lines of the Intune Management Extension and AppDiscovery.log.
    public static class Detection
    {
        // A line such as: Get policies = [{"Id":"...","Name":"...","DetectionRule":"[{...}]"}]. The rules of each app are added to
        // rules by the id of the app (lower case). Returns the number of apps that had rules.
        public static int FromPolicyLine(string line, Dictionary<string, List<DetectionRule>> rules)
        {
            if (line == null || line.IndexOf("DetectionRule", StringComparison.OrdinalIgnoreCase) < 0) return 0;
            int p = line.IndexOf("= [", StringComparison.Ordinal);
            if (p < 0) p = line.IndexOf("=[", StringComparison.Ordinal);
            if (p < 0) return 0;
            int end;
            bool complete;
            int start = line.IndexOf('[', p);
            object root = Json.Parse(line, start, false, out end, out complete);
            if (!complete) return 0;
            List<object> apps = root as List<object>;
            if (apps == null)
            {
                Dictionary<string, object> one = root as Dictionary<string, object>;
                if (one == null) return 0;
                apps = new List<object>();
                apps.Add(one);
            }
            int n = 0;
            foreach (object o in apps)
            {
                Dictionary<string, object> app = o as Dictionary<string, object>;
                if (app == null) continue;
                string id = Json.Text(Json.Get(app, "Id"));
                if (string.IsNullOrEmpty(id)) continue;
                List<DetectionRule> list = Rules(Json.Get(app, "DetectionRule"));
                if (list.Count == 0) continue;
                rules[id.Trim().ToLowerInvariant()] = list;
                n++;
            }
            return n;
        }

        // The rules in a DetectionRule value: a JSON text of an array, or the array itself.
        public static List<DetectionRule> Rules(object value)
        {
            List<DetectionRule> list = new List<DetectionRule>();
            object v = value;
            string text = v as string;
            if (text != null)
            {
                bool ok;
                v = Json.Parse(text, out ok);
                if (!ok) return list;
            }
            List<object> items = v as List<object>;
            if (items == null)
            {
                Dictionary<string, object> one = v as Dictionary<string, object>;
                if (one == null) return list;
                items = new List<object>();
                items.Add(one);
            }
            foreach (object o in items)
            {
                Dictionary<string, object> rule = o as Dictionary<string, object>;
                if (rule == null) continue;
                object dt = Json.Get(rule, "DetectionText");
                Dictionary<string, object> d = dt as Dictionary<string, object>;
                string s = dt as string;
                if (d == null && s != null)
                {
                    bool ok;
                    d = Json.Parse(s, out ok) as Dictionary<string, object>;
                    if (!ok) d = null;
                }
                if (d == null) d = rule;
                DetectionRule r = One(d);
                if (r != null) list.Add(r);
                if (list.Count >= 6) break;
            }
            return list;
        }

        static DetectionRule One(Dictionary<string, object> d)
        {
            string script = Json.Text(Json.Get(d, "ScriptBody"));
            string code = Json.Text(Json.Get(d, "ProductCode"));
            string key = Json.Text(Json.Get(d, "KeyPath"));
            string name = Json.Text(Json.Get(d, "FileOrFolderName"));
            string path = Json.Text(Json.Get(d, "Path"));
            DetectionRule r = new DetectionRule();
            if (!string.IsNullOrEmpty(code))
            {
                r.Kind = "msi";
                r.ProductCode = Braces(code);
                r.Text = "MSI product code " + r.ProductCode;
            }
            else if (!string.IsNullOrEmpty(key))
            {
                r.Kind = "registry";
                string value = Json.Text(Json.Get(d, "ValueName"));
                r.Text = "registry key " + key + (!string.IsNullOrEmpty(value) ? ", value " + value : "");
            }
            else if (!string.IsNullOrEmpty(name) || !string.IsNullOrEmpty(path))
            {
                r.Kind = "file";
                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(path)) r.Text = "file " + name + " in " + path;
                else if (!string.IsNullOrEmpty(name)) r.Text = "file " + name;
                else r.Text = "folder " + path;
            }
            else if (!string.IsNullOrEmpty(script))
            {
                r.Kind = "script";
                r.Text = "a detection script";
            }
            else return null;
            return r;
        }

        public static string Braces(string code)
        {
            string c = (code ?? "").Trim();
            if (c.Length == 0) return "";
            if (!c.StartsWith("{", StringComparison.Ordinal)) c = "{" + c;
            if (!c.EndsWith("}", StringComparison.Ordinal)) c = c + "}";
            return c.ToUpperInvariant();
        }

        // All the rules in one phrase: "file notes.exe in C:\Program Files\Northwind\Notes".
        public static string Describe(List<DetectionRule> rules)
        {
            if (rules == null || rules.Count == 0) return "";
            List<string> parts = new List<string>();
            foreach (DetectionRule r in rules) if (!parts.Contains(r.Text)) parts.Add(r.Text);
            return string.Join("; ", parts.ToArray());
        }

        // The MSI product code that one of the rules names, or "".
        public static string ProductCode(List<DetectionRule> rules)
        {
            if (rules == null) return "";
            foreach (DetectionRule r in rules) if (r.ProductCode.Length > 0) return r.ProductCode;
            return "";
        }

        // AppDiscovery.log: "+++ MSI application not discovered [MSI Product Code: {7E3F...}, MSI Product version: ]".
        public static bool Discovery(string line, out string productCode, out bool discovered)
        {
            productCode = "";
            discovered = false;
            if (line == null) return false;
            int p = line.IndexOf("MSI Product Code:", StringComparison.Ordinal);
            if (p < 0) return false;
            int a = line.IndexOf('{', p);
            int b = a < 0 ? -1 : line.IndexOf('}', a);
            if (a < 0 || b < 0 || b - a > 40) return false;
            productCode = line.Substring(a, b - a + 1).ToUpperInvariant();
            discovered = line.IndexOf("not discovered", StringComparison.OrdinalIgnoreCase) < 0 && line.IndexOf("discovered", StringComparison.OrdinalIgnoreCase) >= 0;
            return true;
        }
    }
}
