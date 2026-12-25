using System.Globalization;
using System.Windows.Automation;
namespace Eeh;

record Control(AutomationElement E, string Name, string Kind, int X, int Y, int W, int H, bool Enabled, bool Password)
{
    public int Cx => X + W / 2; public int Cy => Y + H / 2;
    /// Checked? Selected tab? What is typed in it? (Password boxes are never read.)
    public string State()
    {
        try
        {
            var s = "";
            if (E.TryGetCachedPattern(TogglePattern.Pattern, out var t)) s += ((TogglePattern)t).Cached.ToggleState switch { ToggleState.On => " " + L.T("[checked]"), ToggleState.Off => " " + L.T("[unchecked]"), _ => " " + L.T("[mixed]") };
            if (E.TryGetCachedPattern(SelectionItemPattern.Pattern, out var i) && ((SelectionItemPattern)i).Cached.IsSelected) s += " " + L.T("[selected]");
            if (!Password && Kind is "Edit" or "ComboBox" && !Password && E.TryGetCachedPattern(ValuePattern.Pattern, out var v) && ((ValuePattern)v).Cached.Value is { Length: > 0 } d) s += $" =\"{(d.Length > 40 ? d[..40] + "…" : d).ReplaceLineEndings(" ")}\"";
            return s;
        }
        catch (Exception) { return ""; }
    }
}

/// The Windows accessibility tree: names of buttons and boxes without needing a screenshot
static class Ui
{
    static readonly HashSet<ControlType> Interesting = [ControlType.Button, ControlType.CheckBox, ControlType.ComboBox, ControlType.Edit, ControlType.Hyperlink,
        ControlType.ListItem, ControlType.MenuItem, ControlType.RadioButton, ControlType.TabItem, ControlType.TreeItem, ControlType.Slider, ControlType.Document, ControlType.SplitButton];

    public static List<Control> Collect(IntPtr h, bool all = false, int ms = 5000)
    {
        List<Control>? l = null; Exception? error = null;
        var t = new Thread(() => { try { l = Scan(h, all); } catch (Exception x) { error = x; } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.MTA); t.Start();
        if (!t.Join(ms)) throw L.X("The window did not list its controls in time, use 'read' or 'look'");
        if (error != null) throw error;
        return l!;
    }

    static List<Control> Scan(IntPtr h, bool all)
    {
        var cr = new CacheRequest { TreeFilter = Automation.ControlViewCondition, AutomationElementMode = AutomationElementMode.Full };
        foreach (var p in new[] { AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.BoundingRectangleProperty,
            AutomationElement.IsEnabledProperty, AutomationElement.IsPasswordProperty, AutomationElement.IsOffscreenProperty, AutomationElement.AutomationIdProperty,
            TogglePattern.ToggleStateProperty, SelectionItemPattern.IsSelectedProperty, ValuePattern.ValueProperty }) cr.Add(p);
        cr.Add(TogglePattern.Pattern); cr.Add(SelectionItemPattern.Pattern); cr.Add(ValuePattern.Pattern);
        var l = new List<Control>();
        using (cr.Activate())
            foreach (AutomationElement e in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, Automation.ControlViewCondition))
            {
                var c = e.Cached; var r = c.BoundingRectangle;
                if (r.IsEmpty || !double.IsFinite(r.X + r.Y + r.Width + r.Height) || r.Width < 1 || r.Height < 1 || c.IsOffscreen) continue;
                if (!all && !Interesting.Contains(c.ControlType)) continue;
                var name = c.Name; if (string.IsNullOrWhiteSpace(name)) name = c.AutomationId;
                l.Add(new(e, name ?? "", c.ControlType.ProgrammaticName.Replace("ControlType.", ""), (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height, c.IsEnabled, c.IsPassword));
            }
        return l;
    }

    public static Control? Find(List<Control> l, string name) =>
        l.FirstOrDefault(o => Same(o.Name, name) && o.Enabled) ?? l.FirstOrDefault(o => Has(o.Name, name) && o.Enabled);

    // Compared in the user's culture and in the neutral one: "FILE" = "file" must hold on a Turkish Windows too, where I and i are different letters
    static readonly CompareInfo[] Cultures = [CultureInfo.CurrentUICulture.CompareInfo, CultureInfo.InvariantCulture.CompareInfo];
    const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    public static bool Same(string a, string b) => Cultures.Any(k => k.Compare(a.Trim(), b.Trim(), Loose) == 0);
    public static bool Has(string a, string b) => b.Trim() != "" && Cultures.Any(k => k.IndexOf(a, b.Trim(), Loose) >= 0);

    /// 0 = the same, 1 = nothing in common (edit distance / length)
    public static double Distance(string a, string b)
    {
        a = a.Trim().ToLowerInvariant(); b = b.Trim().ToLowerInvariant(); if (a.Length == 0 || b.Length == 0) return 1;
        var s = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int c = s[0]; s[0] = i;
            for (int j = 1; j <= b.Length; j++) { int u = s[j]; s[j] = Math.Min(Math.Min(s[j], s[j - 1]) + 1, c + (a[i - 1] == b[j - 1] ? 0 : 1)); c = u; }
        }
        return s[^1] / (double)Math.Max(a.Length, b.Length);
    }

    /// Presses without moving the mouse; false if the control does not support it
    public static bool QuietPress(Control o)
    {
        try
        {
            if (o.E.TryGetCurrentPattern(InvokePattern.Pattern, out var i)) { ((InvokePattern)i).Invoke(); return true; }
            if (o.E.TryGetCurrentPattern(TogglePattern.Pattern, out var t)) { ((TogglePattern)t).Toggle(); return true; }
            if (o.E.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var s)) { ((SelectionItemPattern)s).Select(); return true; }
            if (o.E.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var x))
            {
                var p = (ExpandCollapsePattern)x;
                if (p.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) p.Expand(); else p.Collapse();
                return true;
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        return false;
    }

    public static bool QuietFill(Control o, string s)
    {
        if (o.Password) throw L.X("I don't type into password boxes, the user fills those in");
        if (!o.E.TryGetCurrentPattern(ValuePattern.Pattern, out var v) || ((ValuePattern)v).Current.IsReadOnly) return false;
        ((ValuePattern)v).SetValue(s); return true;
    }

    public static bool PasswordHasFocus()
    {
        try { return AutomationElement.FocusedElement?.Current.IsPassword == true; } catch { return false; }
    }
}
