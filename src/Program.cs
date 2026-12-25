using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Eeh;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
L.Load();
var folder = Path.Combine(Path.GetTempPath(), "eeh"); Directory.CreateDirectory(folder);
var statePath = Path.Combine(folder, "last.json");
var words = new List<string>(); var opt = new Dictionary<string, string>();
for (int i = 0; i < args.Length; i++)
{
    var a = args[i].StartsWith('-') ? Words.Of(args[i]) : args[i];
    if (Words.TakesValue(a))
    {
        if (i + 1 >= args.Length) return Fail(L.T("{0} needs a value", args[i]), 2);
        opt[a] = args[++i];
    }
    else if (Words.IsSwitch(a)) opt[a] = "";
    else if (a is "--version") { Console.WriteLine("eeh " + typeof(Shot).Assembly.GetName().Version!.ToString(3)); return 0; }
    else if (a is "--help" or "-h" or "/?") words = ["help"];
    else if (a.StartsWith("--")) return Fail(L.T("Unknown option: {0}", args[i]), 2);
    else words.Add(a);
}
if (opt.TryGetValue("--lang", out var lang)) L.Load(lang);
if (opt.TryGetValue("--then", out var then) && (opt["--then"] = Words.Of(then)) is not ("read" or "look" or "controls")) return Fail(L.T("--then must be read, look or controls"), 2);
Shot.OcrLanguage = opt.GetValueOrDefault("--ocr-lang");
Window? locked = null; // during 'do': the same window even if its title changes
var clock = Stopwatch.StartNew();
try { return await Run(); }
catch (Exception x) { return Fail(x.Message, 1); }

int Fail(string message, int code) { Console.WriteLine(L.T("ERROR: {0}", Redact.Clean(message))); return code; }

async Task<int> Run()
{
    switch (words.Count == 0 ? "" : Words.Of(words[0]))
    {
        case "windows":
            var front = Native.GetForegroundWindow();
            foreach (var p in Native.Windows())
                Say($"{(p.Handle == front ? "*" : " ")} #{p.Handle:X} {p.Program} | {p.Title} | {(p.Minimized ? L.T("minimized") : $"{p.X},{p.Y} {p.W}x{p.H}")}");
            return 0;
        case "look":
        {
            var (g, h) = Grab(); var path = Path.GetFullPath(opt.GetValueOrDefault("-o") ?? Path.Combine(folder, "look.jpg"));
            var (w, hh) = g.Save(path, Int(opt.GetValueOrDefault("-b") ?? "1400", "-b"));
            var z = h == 0 ? default : Native.Rect(h);
            File.WriteAllText(statePath, JsonSerializer.Serialize(new double[] { g.X, g.Y, g.W / (double)w, h, z.L, z.T, z.R, z.B }));
            Say(L.T("{0} ({1}x{2}, on screen {3},{4} {5}x{6}). To click a point of the picture: \"click @x,y\"", path, w, hh, g.X, g.Y, g.W, g.H));
            return 0;
        }
        case "read":
            PrintLines(await Grab().g.Read(opt.ContainsKey("--thorough")));
            return 0;
        case "controls":
            foreach (var o in Ui.Collect((Target() ?? throw L.X("'{0}' needs a window: -p <window>", "controls")).Handle, opt.ContainsKey("--all")).Where(o => Wanted(o.Name)))
                Say($"{o.Cx},{o.Cy}\t{o.Kind}\t{(o.Name.Length > 90 ? o.Name[..90] + "…" : o.Name)}{o.State()}{(o.Enabled ? "" : " " + L.T("(disabled)"))}{(o.Password ? " " + L.T("(password box)") : "")}");
            return 0;
        case "wait":
            Say(await Wait([.. words.Skip(1)])); return 0;
        case "do": return await Do([.. words.Skip(1)]);
        case "listen": return Listen();
        case "" or "help": Console.WriteLine(L.T(Help.Text)); return 0;
        default: return Fail(L.T("Unknown command: {0}. Run eeh without anything for help", words[0]), 2);
    }
}

static int Int(string s, string name) => int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v) ? v : throw L.X("{0} must be a number", name);

// --diff: lines that were not in the last reading of the same window. Only hashes go to disk, never the text.
void PrintLines(List<TextLine> l)
{
    l = [.. l.OrderBy(y => y.Cy / 16).ThenBy(y => y.X)]; // top to bottom, left to right
    static string Hash(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s)))[..12];
    var path = Path.Combine(folder, $"read-{Target()?.Handle ?? 0}.txt"); var old = File.Exists(path) ? File.ReadAllLines(path).ToList() : null;
    if (!opt.ContainsKey("-r")) File.WriteAllLines(path, l.Select(y => Hash(y.Text)));
    bool diff = opt.ContainsKey("--diff") && old != null && !opt.ContainsKey("-r"); int same = 0;
    foreach (var y in l) { if (diff && old!.Remove(Hash(y.Text))) same++; else if (Wanted(y.Text)) Say($"{y.Cx},{y.Cy}\t{y.Text}"); }
    if (diff) Say(L.T("({0} unchanged, {1} gone)", same, old!.Count));
}

// -a "Gold|Energy": only lines that contain one of these
bool Wanted(string s) => !opt.TryGetValue("-a", out var a) || a.Split('|', StringSplitOptions.RemoveEmptyEntries).Any(q => Ui.Has(s, q));

void Say(string s) => Console.WriteLine(Redact.Clean(s));

Window? Target()
{
    if (!opt.TryGetValue("-p", out var name)) return null;
    var l = Native.Windows();
    if (locked != null) return l.FirstOrDefault(p => p.Handle == locked.Handle) ?? throw L.X("The window was closed");
    if (name.StartsWith('#') && long.TryParse(name[1..], NumberStyles.HexNumber, null, out var id)) return l.FirstOrDefault(p => p.Handle == (IntPtr)id) ?? throw L.X("Window not found: {0}", name);
    return l.FirstOrDefault(p => Ui.Same(p.Title, name) || Ui.Same(p.Program, name)) ?? l.FirstOrDefault(p => Ui.Has(p.Title, name) || Ui.Has(p.Program, name)) ?? throw L.X("Window not found: {0}", name);
}

(Shot g, IntPtr h) Grab()
{
    var a = Whole(); if (!opt.TryGetValue("-r", out var b)) return a;
    var s = b.Split(',').Select(q => int.TryParse(q, out var v) ? v : throw L.X("-r must be x,y,width,height")).ToArray();
    return s.Length == 4 ? (a.g.Crop(s[0], s[1], s[2], s[3]), a.h) : throw L.X("-r must be x,y,width,height");
}

(Shot g, IntPtr h) Whole()
{
    var p = Target();
    if (p == null)
    {
        int x = Native.GetSystemMetrics(76), y = Native.GetSystemMetrics(77), w = Native.GetSystemMetrics(78), h = Native.GetSystemMetrics(79);
        return (Native.Capture(x, y, w, h), 0);
    }
    if (p.Minimized) throw L.X("{0} is minimized, there is nothing to see", p.Title);
    return (Native.Capture(p.X, p.Y, p.W, p.H, opt.ContainsKey("--screen") ? 0 : p.Handle), p.Handle);
}

async Task<string> Wait(string[] a)
{
    var (kind, text, sec) = Words.ParseWait(a);
    var s = Stopwatch.StartNew(); var first = Grab().g.Fingerprint(); var previous = first; double calm = 0; var moves = new Queue<double>();
    while (s.Elapsed.TotalSeconds < sec)
    {
        if (kind is "text" or "gone")
        {
            var y = (await Grab().g.Read(opt.ContainsKey("--thorough"))).FirstOrDefault(y => Ui.Has(y.Text, text));
            if (kind == "gone") { if (y == null) return L.T("gone: {0} ({1:0.0} s)", text, s.Elapsed.TotalSeconds); }
            else if (y != null) return L.T("appeared: {0},{1} {2} ({3:0.0} s)", y.Cx, y.Cy, y.Text, s.Elapsed.TotalSeconds);
            await Task.Delay(250); continue;
        }
        await Task.Delay(120); var now = Grab().g.Fingerprint(); double t = s.Elapsed.TotalSeconds;
        if (kind == "change") { var f = Shot.Difference(first, now); if (f >= 0.5) return L.T("changed: {0:0.0}% ({1:0.0} s)", f, t); }
        else
        {
            var f = Shot.Difference(previous, now); previous = now; if (f >= 0.2) calm = t;
            if (t - calm >= 0.6) return L.T("still ({0:0.0} s)", t);
            // The background of a game never stops: ten frames in a row with only a little movement count as arrived
            moves.Enqueue(f); if (moves.Count > 10) moves.Dequeue();
            if (moves.Count == 10 && moves.Max() < 12) return L.T("settled, the background keeps moving (at most {0:0.0}%, {1:0.0} s)", moves.Max(), t);
        }
    }
    throw L.X("Did not happen within {0:0.#} s: {1}", sec, $"{kind} {text}".Trim());
}

async Task<int> Do(List<string> steps)
{
    var p = Target() ?? throw L.X("'{0}' needs a window: -p <window>", "do");
    if (steps.Count == 0) throw L.X("No steps given");
    // Never touches terminals (an agent could give itself permissions there) or Windows security prompts
    if (p.Program.ToLowerInvariant() is "windowsterminal" or "openconsole" or "conhost" or "powershell_ise" or "wezterm-gui" or "alacritty" or "mintty" or "conemu64" or "conemu"
            or "claude" or "consent" or "credentialuibroker" or "securityhealthhost" or "sechealthui"
        || Native.ClassOf(p.Handle) is "ConsoleWindowClass" or "CASCADIA_HOSTING_WINDOW_CLASS" or "PseudoConsoleWindow")
        throw L.X("I don't touch {0} windows (terminals and security prompts are off limits)", p.Program);
    locked = p; var before = p.Minimized ? null : Grab().g.Fingerprint(); Native.POINT? ours = null;

    // Before real mouse or keyboard input: is the window in front, has the user taken the mouse?
    void Ready()
    {
        if (ours is { } b && Native.GetCursorPos(out var n) && Math.Abs(n.X - b.X) + Math.Abs(n.Y - b.Y) > 12)
            throw L.X("The user moved the mouse, stopped");
        if (Native.GetForegroundWindow() != p.Handle)
        {
            if (Native.IsIconic(p.Handle)) { Native.ShowWindow(p.Handle, 9); Thread.Sleep(300); }
            if (!Native.BringToFront(p.Handle)) throw L.X("{0} did not come to the front, nothing was typed or clicked", p.Title);
        }
    }
    void Mark() { if (Native.GetCursorPos(out var n)) ours = n; }
    (int x, int y) Point(string s)
    {
        bool picture = s.StartsWith('@'); var q = s.TrimStart('@').Split(',');
        if (q.Length != 2 || !int.TryParse(q[0], out int x) || !int.TryParse(q[1], out int y)) throw L.X("Not a point: {0}", s);
        var r = Native.Rect(p.Handle);
        if (picture)
        {
            if (!File.Exists(statePath)) throw L.X("@x,y needs a picture first: run look");
            var d = JsonSerializer.Deserialize<double[]>(File.ReadAllText(statePath))!; x = (int)(d[0] + x * d[2]); y = (int)(d[1] + y * d[2]);
            if (d.Length < 8 || d[3] != p.Handle || d[4] != r.L || d[5] != r.T || d[6] != r.R || d[7] != r.B) throw L.X("The last picture is of another window, or the window has moved: look again");
        }
        if (x < r.L || y < r.T || x >= r.R || y >= r.B) throw L.X("{0},{1} is outside this window", x, y);
        return (x, y);
    }
    // When several places match a name, never guess: list them, #2 picks one. Boxes almost on top of each other (a row and its button) count as one.
    T? Pick<T>(List<T> l, int index, Func<T, (int x, int y)> at, Func<T, string> name) where T : class
    {
        var one = new List<T>(); foreach (var q in l) if (!one.Any(t => Math.Abs(at(t).x - at(q).x) < 25 && Math.Abs(at(t).y - at(q).y) < 12)) one.Add(q);
        if (one.Count == 0) return null;
        if (index > 0) return index <= one.Count ? one[index - 1] : throw L.X("There is no #{0}, only {1} matches", index, one.Count);
        if (one.Count > 1) throw L.X("Several matches, nothing was clicked: {0}", string.Join(" | ", one.Take(8).Select((q, i) => $"#{i + 1} {at(q).x},{at(q).y} {name(q)}")));
        return one[0];
    }

    async Task<string> Click(string target, string button, int times)
    {
        int x, y; string how; int index = 0; target = target.Trim();
        if (target == "") throw L.X("Nothing to click was given");
        if (Regex.Match(target, @"^(.+?)\s*#(\d+)$") is { Success: true } m) { target = m.Groups[1].Value; index = int.Parse(m.Groups[2].Value); }
        if (Regex.IsMatch(target, @"^@?-?\d+,-?\d+$")) { (x, y) = Point(target); how = $"{x},{y}"; }
        else
        {
            // Order: control with exactly this name, exactly this text, control containing it, text containing it
            List<Control> d = []; try { d = [.. Ui.Collect(p.Handle).Where(o => o.Enabled)]; } catch (Exception) { }
            Control? Ctl(Func<string, string, bool> fits) => Pick([.. d.Where(o => fits(o.Name, target))], index, o => (o.Cx, o.Cy), o => o.Name);
            TextLine? Txt(List<TextLine> l, Func<string, string, bool> fits) => Pick([.. l.Where(q => fits(q.Text, target)).Select(q => q.Narrow(target)).OrderBy(q => q.Cy / 16).ThenBy(q => q.X)], index, q => (q.Cx, q.Cy), q => q.Text);
            TextLine? q = null; List<TextLine> l = []; var o = Ctl(Ui.Same);
            if (o == null)
            {
                Ready(); var g = Grab().g; l = await g.Read(); q = Txt(l, Ui.Same);
                if (q == null) { l = await g.Read(true, l); q = Txt(l, Ui.Same); }
                if (q == null && (o = Ctl(Ui.Has)) == null) q = Txt(l, Ui.Has);
            }
            if (o != null && button == "left" && times == 1 && Ui.QuietPress(o)) return L.T("{0} \"{1}\" (mouse not moved)", o.Kind, o.Name);
            if (o != null) { (x, y) = (o.Cx, o.Cy); how = $"{o.Kind} \"{o.Name}\" {x},{y}"; }
            else if (q != null) { (x, y) = (q.Cx, q.Cy); how = L.T("text \"{0}\" {1},{2}", q.Text, x, y); }
            else
            {
                var near = string.Join(" | ", l.Select(q => (q, u: Ui.Distance(q.Text, target))).Where(t => t.u <= 0.45).OrderBy(t => t.u).Take(3).Select(t => $"{t.q.Cx},{t.q.Cy} {t.q.Text}"));
                throw new NotFound(near == "" ? L.T("Not found: {0}", target) : L.T("Not found: {0}. Similar: {1}", target, near));
            }
            Point($"{x},{y}");
        }
        Ready(); if (button == "none") { Native.SetCursorPos(x, y); await Task.Delay(500); } else Native.Click(x, y, button, times);
        Mark(); return how;
    }

    for (int i = 0; i < steps.Count; i++)
    {
        var a = steps[i].Trim(); int b = a.IndexOf(' '); var verb = Words.Of(b < 0 ? a : a[..b]); var arg = b < 0 ? "" : a[(b + 1)..]; string result = L.T("done");
        var shown = verb is "type" or "fill" ? verb : a; // what was typed is not repeated in the output
        try
        {
            switch (verb)
            {
                case "click": result = await Click(arg, "left", 1); break;
                case "double": result = await Click(arg, "left", 2); break;
                case "right": result = await Click(arg, "right", 1); break;
                case "hover": result = await Click(arg, "none", 1); break;
                case "click-if": try { result = await Click(arg, "left", 1); } catch (NotFound) { result = L.T("not there, skipped"); } break;
                case "type":
                    Ready(); if (Ui.PasswordHasFocus()) throw L.X("I don't type into password boxes, the user fills those in");
                    Native.Type(arg); Mark(); break;
                case "fill":
                    int e = arg.IndexOf('='); if (e < 1) throw L.X("Use fill <box>=<text>");
                    var k = Ui.Find([.. Ui.Collect(p.Handle).Where(o => o.Kind is "Edit" or "ComboBox" or "Document")], arg[..e]) ?? throw L.X("Box not found: {0}", arg[..e]);
                    if (!Ui.QuietFill(k, arg[(e + 1)..])) throw L.X("This box cannot be filled directly: click it, then use type");
                    result = L.T("\"{0}\" filled in", k.Name); break;
                case "key":
                    var t = Native.ParseKeys(arg); if (t.Contains(91)) throw L.X("Shortcuts with the Windows key are switched off");
                    Ready(); Native.Press(t); Mark(); break;
                case "scroll":
                    var sc = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (sc.Length == 0) throw L.X("Use scroll <steps> [x,y], minus is down");
                    int n = Int(sc[0], "scroll"); var at = sc.Length > 1 ? Point(sc[1]) : ((int, int)?)null; Ready(); var r = Native.Rect(p.Handle);
                    if (at is { } w) Native.SetCursorPos(w.Item1, w.Item2);
                    else if (Native.GetCursorPos(out var c) && (c.X < r.L || c.X >= r.R || c.Y < r.T || c.Y >= r.B)) Native.SetCursorPos((r.L + r.R) / 2, (r.T + r.B) / 2);
                    Native.Scroll(n); Mark(); break;
                case "drag":
                    var q = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (q.Length != 2) throw L.X("Use drag x,y x,y");
                    var (x1, y1) = Point(q[0]); var (x2, y2) = Point(q[1]); Ready(); Native.Drag(x1, y1, x2, y2); Mark(); break;
                case "wait-text" or "wait-gone" or "wait-still" or "wait-change":
                    result = await Wait([verb[5..], .. arg.Split(' ', StringSplitOptions.RemoveEmptyEntries)]); break;
                case "sleep": await Task.Delay(Math.Clamp(Int(arg, "sleep"), 0, 60_000)); break;
                default: throw L.X("Unknown step: {0}", verb);
            }
        }
        catch (Exception x)
        {
            Say(L.T("{0}. {1} -> ERROR: {2} ({3} steps left undone)", i + 1, shown, x.Message, steps.Count - i - 1)); await Then(); return 1;
        }
        Say($"{i + 1}. {shown} -> {result}");
    }
    if (before != null)
    {
        if (Native.Windows().Any(q => q.Handle == p.Handle && !q.Minimized && q.W == p.W && q.H == p.H)) Say(L.T("Window changed by {0:0.0}% ({1:0.0} s)", Shot.Difference(before, Grab().g.Fingerprint()), clock.Elapsed.TotalSeconds));
        else Say(L.T("The window was closed, moved or resized"));
    }
    return await Then();
}

async Task<int> Then()
{
    if (!opt.TryGetValue("--then", out var n)) return 0;
    words = [n]; return await Run();
}

int Listen()
{
    if (!double.TryParse(opt.GetValueOrDefault("-s") ?? "10", CultureInfo.InvariantCulture, out var sec)) throw L.X("{0} must be a number", "-s");
    sec = Math.Clamp(sec, 1, 300);
    var s = opt.TryGetValue("-w", out var file) ? Ear.FromFile(file) : Ear.Record(sec); if (file != null) sec = s.Length / 16000.0; var r = Ear.Analyse(s);
    if (r.peak < -70) { Say(L.T("Listened {0:0} s: no sound", sec)); return 0; }
    Say(L.T("{0:0} s: average {1:0} dB, peak {2:0} dB, silent {3:0}%, bass/mid/treble {4:0}/{5:0}/{6:0}%, tempo {7}", sec, r.db, r.peak, r.silent, r.bass, r.mid, r.treble,
        r.bpm > 0 ? L.T("~{0:0} BPM (a guess, may be half or double)", r.bpm) : L.T("unclear")));
    if (!opt.ContainsKey("--transcribe") && !opt.ContainsKey("--keep")) return 0;
    var wav = Path.Combine(folder, "listen.wav"); Ear.Wav(wav, s);
    try { if (opt.ContainsKey("--transcribe")) Say(L.T("Said: {0}", Ear.Transcribe(wav, opt.GetValueOrDefault("-d") ?? "auto"))); }
    finally { if (!opt.ContainsKey("--keep")) File.Delete(wav); }
    if (opt.ContainsKey("--keep")) Say(wav);
    return 0;
}

sealed class NotFound(string m) : Exception(m);

static class Help
{
    public const string Text = """
        eeh: see, read, touch and hear a Windows computer from the command line

          windows                          open windows (* is the one in front)
          look     [-p window] [-b 1400]   saves a picture, even of a covered window (-b: longest side, -o: file)
          read     [-p window]             the text on the screen, with coordinates
                   --thorough              also light text on coloured buttons (slower)
                   --diff                  only lines that are new since the last read
          controls  -p window [--all]      buttons and boxes by name (the cheapest way to look)
          wait     [-p window] change|still|text <text>|gone <text> [seconds]
          do        -p window "step" "step" ... [--then read|look|controls]
             click <name|x,y|@x,y>   double ...   right ...   hover ...   click-if <name>  (no error when missing)
             type <text>   fill <box>=<text>   key ctrl+s   scroll <steps> [x,y]  (minus is down)   drag x,y x,y
             wait-text <text> [s]   wait-gone <text> [s]   wait-still [s]   wait-change [s]   sleep <ms>
             @x,y is a point in the last 'look' picture. Several matches: click <name> #2
          listen   [-s 10] [-w file.mp3]   what the computer is playing, never the microphone
                   --transcribe [-d en]    speech to text (needs whisper.cpp)     --keep  keeps the wav

          -p Notepad or -p #1A04F          window by title, program or number
          -r x,y,width,height              only this part of the screen (small text is enlarged first)
          -a "Gold|Energy"                 read/controls: only lines containing one of these
          --screen                         copy the screen instead of asking the window (full screen games)
          --ocr-lang ar                    language of the text to read (default: your Windows languages)
          --lang en                        language of the messages      --version
        """;
}
