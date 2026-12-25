using System.Diagnostics;
using System.IO;
using NAudio.Wave;
namespace Eeh;

/// The sound the computer is playing (never the microphone)
static class Ear
{
    const int Hz = 16000;

    public static float[] Record(double seconds)
    {
        using var c = new WasapiLoopbackCapture();
        var raw = new List<float>(); int channels = c.WaveFormat.Channels, rate = c.WaveFormat.SampleRate;
        var clock = Stopwatch.StartNew(); var gate = new object();
        c.DataAvailable += (_, e) =>
        {
            lock (gate)
            {
                int n = e.BytesRecorded / 4 / channels;
                // Windows sends nothing while nothing plays: fill the gap with silence
                int expected = (int)(clock.Elapsed.TotalSeconds * rate) - n - rate / 5;
                while (raw.Count < expected) raw.Add(0);
                for (int i = 0; i < n; i++)
                {
                    float t = 0; for (int k = 0; k < channels; k++) t += BitConverter.ToSingle(e.Buffer, (i * channels + k) * 4);
                    raw.Add(t / channels);
                }
            }
        };
        using var done = new ManualResetEventSlim(); c.RecordingStopped += (_, _) => done.Set();
        c.StartRecording(); Thread.Sleep((int)(seconds * 1000)); c.StopRecording(); done.Wait(2000);
        lock (gate)
        {
            while (raw.Count < seconds * rate) raw.Add(0);
            // Down to 16 kHz (the box average works as a simple low pass filter)
            var o = new float[(int)((long)raw.Count * Hz / rate)]; double step = rate / (double)Hz;
            for (int i = 0; i < o.Length; i++)
            {
                int a = (int)(i * step), b = Math.Min(raw.Count, Math.Max(a + 1, (int)((i + 1) * step))); float t = 0;
                for (int j = a; j < b; j++) t += raw[j];
                o[i] = t / (b - a);
            }
            return o;
        }
    }

    public static float[] FromFile(string path)
    {
        using var r = new MediaFoundationReader(path);
        using var d = new MediaFoundationResampler(r, WaveFormat.CreateIeeeFloatWaveFormat(Hz, 1));
        var l = new List<float>(); var b = new byte[Hz * 4]; int n;
        while ((n = d.Read(b, 0, b.Length)) > 0) for (int i = 0; i + 3 < n; i += 4) l.Add(BitConverter.ToSingle(b, i));
        return [.. l];
    }

    public static void Wav(string path, float[] s)
    {
        using var w = new WaveFileWriter(path, new WaveFormat(Hz, 16, 1));
        foreach (var v in s) w.WriteSample(Math.Clamp(v, -1, 1));
    }

    public static (double db, double peak, double silent, double bass, double mid, double treble, double bpm) Analyse(float[] s)
    {
        double e = 0, peak = 0; foreach (var v in s) { e += v * v; peak = Math.Max(peak, Math.Abs(v)); }
        static double Db(double g) => g <= 1e-6 ? -120 : 20 * Math.Log10(g);
        const int N = 1024, A = 256; int frames = Math.Max(0, (s.Length - N) / A);
        var flux = new double[frames]; var last = new double[N / 2]; double b = 0, o = 0, t = 0; int quiet = 0;
        var re = new double[N]; var im = new double[N];
        for (int k = 0; k < frames; k++)
        {
            double g = 0;
            for (int i = 0; i < N; i++) { double v = s[k * A + i]; g += v * v; re[i] = v * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N)); im[i] = 0; }
            if (Db(Math.Sqrt(g / N)) < -50) quiet++;
            Fft(re, im); double rise = 0;
            for (int i = 1; i < N / 2; i++)
            {
                double m = Math.Sqrt(re[i] * re[i] + im[i] * im[i]), f = i * (double)Hz / N;
                if (f < 250) b += m * m; else if (f < 2000) o += m * m; else t += m * m;
                double lg = Math.Log(1 + 50 * m); rise += Math.Max(0, lg - last[i]); last[i] = lg;
            }
            flux[k] = k == 0 ? 0 : rise;
        }
        double total = Math.Max(1e-9, b + o + t);
        return (Db(Math.Sqrt(e / Math.Max(1, s.Length))), Db(peak), frames == 0 ? 100 : 100.0 * quiet / frames, 100 * b / total, 100 * o / total, 100 * t / total, Tempo(flux, (double)Hz / A));
    }

    /// Beat interval from the autocorrelation of the onsets; 0 when there is no clear peak
    static double Tempo(double[] a, double fps)
    {
        if (a.Length < fps * 5) return 0;
        double mean = a.Average(); var x = a.Select(v => v - mean).ToArray(); double zero = x.Sum(v => v * v);
        if (zero < 1e-6) return 0;
        double Corr(int l) { double t = 0; for (int i = l; i < x.Length; i++) t += x[i] * x[i - l]; return t / zero * x.Length / (x.Length - l); }
        double best = 0, bpm = 0;
        for (double q = 60; q <= 190; q += 0.5)
        {
            double l = fps * 60 / q; int i = (int)l; double c = Corr(i) * (1 - (l - i)) + Corr(i + 1) * (l - i);
            double score = c * Math.Exp(-0.5 * Math.Pow(Math.Log2(q / 120) / 0.9, 2));
            if (score > best) { best = score; bpm = q; }
        }
        return best > 0.12 ? bpm : 0;
    }

    static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double angle = -2 * Math.PI / len, wr = Math.Cos(angle), wi = Math.Sin(angle);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int j = 0; j < len / 2; j++)
                {
                    int u = i + j, v = u + len / 2; double tr = re[v] * cr - im[v] * ci, ti = re[v] * ci + im[v] * cr;
                    re[v] = re[u] - tr; im[v] = im[u] - ti; re[u] += tr; im[u] += ti;
                    (cr, ci) = (cr * wr - ci * wi, cr * wi + ci * wr);
                }
            }
        }
    }

    /// Speech to text with whisper.cpp, on this computer. EEH_WHISPER: whisper-cli.exe, EEH_WHISPER_MODEL: the ggml model file
    public static string Transcribe(string wav, string language)
    {
        var exe = Environment.GetEnvironmentVariable("EEH_WHISPER") ?? "whisper-cli"; var model = Environment.GetEnvironmentVariable("EEH_WHISPER_MODEL");
        if (model == null || !File.Exists(model)) return L.T("(no speech model: set EEH_WHISPER_MODEL to a whisper.cpp ggml file and EEH_WHISPER to whisper-cli.exe)");
        var p = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        foreach (var a in new[] { "-m", model, "-f", wav, "-l", language, "-t", Math.Clamp(Environment.ProcessorCount / 2, 1, 12).ToString(), "-nt", "-np" }) p.ArgumentList.Add(a);
        Process s; try { s = Process.Start(p)!; } catch (System.ComponentModel.Win32Exception) { return L.T("(whisper-cli was not found: set EEH_WHISPER to its path)"); }
        using (s)
        {
            s.ErrorDataReceived += (_, _) => { }; s.BeginErrorReadLine();
            var text = s.StandardOutput.ReadToEndAsync();
            if (!s.WaitForExit(120_000)) { s.Kill(true); return L.T("(speech to text took more than 2 minutes)"); }
            return s.ExitCode == 0 ? text.Result.Trim() : L.T("(whisper failed, code {0})", s.ExitCode);
        }
    }
}
