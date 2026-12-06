using System;
using System.Diagnostics;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LedStudio.Core;

/// <summary>Orologio comune a effetti e analisi audio (secondi dall'avvio).</summary>
public static class AppClock
{
    private static readonly Stopwatch Watch = Stopwatch.StartNew();
    public static double Now => Watch.Elapsed.TotalSeconds;
}

/// <summary>Istantanea dell'analisi audio, immutabile e leggibile da qualsiasi thread. Valori 0..1.</summary>
public sealed class AudioFrame
{
    public const int BandCount = 16;
    public static readonly AudioFrame Silent = new();

    public float Level { get; init; }
    /// <summary>Livello per i VU meter: decibel rispetto alla media recente (0,5 = volume medio), più dinamico di <see cref="Level"/>.</summary>
    public float Vu { get; init; }
    /// <summary>Livello VU dei canali sinistro e destro (uguali con audio mono).</summary>
    public float Left { get; init; }
    public float Right { get; init; }
    /// <summary>Picchi con tenuta: restano fermi un attimo e poi ricadono (per i VU meter).</summary>
    public float Peak { get; init; }
    public float PeakLeft { get; init; }
    public float PeakRight { get; init; }
    public float Bass { get; init; }
    public float Mid { get; init; }
    public float Treble { get; init; }
    public float[] Bands { get; init; } = new float[BandCount];
    /// <summary>Istante (AppClock) dell'ultimo battito rilevato.</summary>
    public double LastBeat { get; init; } = -100;
    public int BeatCount { get; init; }
    /// <summary>Fase che avanza più in fretta quando la musica è più forte (per effetti che "scorrono").</summary>
    public double Flow { get; init; }

    /// <summary>Inviluppo del battito: 1 sul colpo, poi decade.</summary>
    public double BeatEnvelope(double now, double decay = 0.18) =>
        now < LastBeat ? 0 : Math.Exp(-(now - LastBeat) / decay);
}

/// <summary>
/// Cattura in loopback (WASAPI) l'audio in riproduzione sul dispositivo predefinito, senza microfono,
/// e ne ricava livello, 16 bande di spettro e battiti. Il guadagno è automatico, così gli effetti
/// funzionano a qualsiasi volume. La cattura è attiva solo mentre serve (effetti musicali).
/// </summary>
public sealed class AudioAnalyzer : IDisposable
{
    private const int FftSize = 1024;
    private readonly object _gate = new();
    private readonly float[] _ring = new float[FftSize];
    private readonly float[] _re = new float[FftSize];
    private readonly float[] _im = new float[FftSize];
    private readonly float[] _window = new float[FftSize];
    private readonly float[] _bands = new float[AudioFrame.BandCount];
    private readonly float[] _bandPeak = new float[AudioFrame.BandCount];
    private int _ringPos;
    private float _level, _levelPeak = 0.05f;
    private float _bassAvg;
    private double _accL, _accR;
    private int _accN;
    private float _vu, _left, _right;
    private double _vuAvgDb = double.NaN;
    private readonly PeakHold _peak = new(), _peakL = new(), _peakR = new();
    private double _lastBeat = -100, _flow, _lastAnalysis;
    private int _beatCount;
    private WasapiLoopbackCapture? _capture;
    private string? _deviceId;
    private Timer? _deviceWatch;
    private volatile AudioFrame _frame = AudioFrame.Silent;

    public AudioAnalyzer()
    {
        for (int i = 0; i < FftSize; i++) _window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftSize - 1)));
        for (int i = 0; i < _bandPeak.Length; i++) _bandPeak[i] = 0.02f;
    }

    /// <summary>Ultima analisi; se non arriva audio (niente in riproduzione) i livelli tornano a zero.</summary>
    public AudioFrame Current
    {
        get
        {
            var f = _frame;
            if (AppClock.Now - _lastAnalysis < 0.25) return f;
            return new AudioFrame { LastBeat = f.LastBeat, BeatCount = f.BeatCount, Flow = f.Flow };
        }
    }
    public bool IsRunning => _capture is not null;
    public string Status { get; private set; } = "Non attiva";

    public void Start()
    {
        lock (_gate)
        {
            if (_capture is not null) return;
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                _deviceId = device.ID;
                var capture = new WasapiLoopbackCapture(device);
                capture.DataAvailable += OnData;
                capture.RecordingStopped += (_, _) => { };
                capture.StartRecording();
                _capture = capture;
                Status = "In ascolto: " + device.FriendlyName;
                _deviceWatch ??= new Timer(_ => CheckDefaultDevice(), null, 3000, 3000);
            }
            catch (Exception ex)
            {
                _capture = null;
                Status = "Audio non disponibile: " + ex.Message;
            }
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _deviceWatch?.Dispose();
            _deviceWatch = null;
            StopCapture();
            _frame = AudioFrame.Silent;
            Status = "Non attiva";
        }
    }

    private void StopCapture()
    {
        var c = _capture;
        _capture = null;
        if (c is null) return;
        c.DataAvailable -= OnData;
        try { c.StopRecording(); } catch { }
        try { c.Dispose(); } catch { }
    }

    /// <summary>Se cambia l'uscita predefinita (es. cuffie collegate) riavvia la cattura sulla nuova.</summary>
    private void CheckDefaultDevice()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var id = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
            lock (_gate)
            {
                if (_capture is not null && id == _deviceId) return;
                StopCapture();
            }
            Start();
        }
        catch { }
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (sender is not WasapiLoopbackCapture cap) return;
        var fmt = cap.WaveFormat;
        int channels = Math.Max(1, fmt.Channels);
        if (fmt.Encoding == WaveFormatEncoding.IeeeFloat && fmt.BitsPerSample == 32)
        {
            int frames = e.BytesRecorded / (4 * channels);
            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                for (int ch = 0; ch < channels; ch++) sum += BitConverter.ToSingle(e.Buffer, (f * channels + ch) * 4);
                float l = BitConverter.ToSingle(e.Buffer, f * channels * 4);
                float r = channels > 1 ? BitConverter.ToSingle(e.Buffer, (f * channels + 1) * 4) : l;
                PushStereo(l, r);
                Push(sum / channels);
            }
        }
        else if (fmt.BitsPerSample == 16)
        {
            int frames = e.BytesRecorded / (2 * channels);
            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                for (int ch = 0; ch < channels; ch++) sum += BitConverter.ToInt16(e.Buffer, (f * channels + ch) * 2) / 32768f;
                float l = BitConverter.ToInt16(e.Buffer, f * channels * 2) / 32768f;
                float r = channels > 1 ? BitConverter.ToInt16(e.Buffer, (f * channels + 1) * 2) / 32768f : l;
                PushStereo(l, r);
                Push(sum / channels);
            }
        }
        else return;

        double now = AppClock.Now;
        if (now - _lastAnalysis < 0.012) return; // ~80 analisi al secondo bastano
        double dt = Math.Min(0.1, now - _lastAnalysis);
        _lastAnalysis = now;
        Analyze(now, dt, fmt.SampleRate);
    }

    private void PushStereo(float l, float r)
    {
        _accL += l * l;
        _accR += r * r;
        _accN++;
    }

    private void Push(float sample)
    {
        _ring[_ringPos] = sample;
        _ringPos = (_ringPos + 1) % FftSize;
    }

    private void Analyze(double now, double dt, int sampleRate)
    {
        // RMS e FFT sugli ultimi FftSize campioni
        double sq = 0;
        for (int i = 0; i < FftSize; i++)
        {
            float s = _ring[(_ringPos + i) % FftSize];
            sq += s * s;
            _re[i] = s * _window[i];
            _im[i] = 0;
        }
        float rms = (float)Math.Sqrt(sq / FftSize);
        Fft(_re, _im);

        // 16 bande logaritmiche da 40 Hz a 16 kHz
        double binHz = (double)sampleRate / FftSize;
        for (int b = 0; b < AudioFrame.BandCount; b++)
        {
            double f0 = 40 * Math.Pow(16000.0 / 40, (double)b / AudioFrame.BandCount);
            double f1 = 40 * Math.Pow(16000.0 / 40, (double)(b + 1) / AudioFrame.BandCount);
            int i0 = Math.Max(1, (int)(f0 / binHz)), i1 = Math.Max(i0 + 1, (int)(f1 / binHz));
            i1 = Math.Min(i1, FftSize / 2);
            double mag = 0;
            for (int i = i0; i < i1; i++) mag = Math.Max(mag, Math.Sqrt(_re[i] * _re[i] + _im[i] * _im[i]));
            float v = (float)mag;
            // guadagno automatico per banda, con soglia minima per non amplificare il silenzio
            _bandPeak[b] = Math.Max(Math.Max(_bandPeak[b] * (float)Math.Pow(0.6, dt), v), 0.02f);
            float norm = v < 0.004f ? 0 : Math.Clamp(v / _bandPeak[b], 0, 1);
            _bands[b] = norm > _bands[b] ? norm * 0.7f + _bands[b] * 0.3f : _bands[b] * 0.82f + norm * 0.18f;
        }

        _levelPeak = Math.Max(Math.Max(_levelPeak * (float)Math.Pow(0.7, dt), rms), 0.02f);
        float lvl = rms < 0.002f ? 0 : Math.Clamp(rms / _levelPeak, 0, 1);
        _level = lvl > _level ? lvl * 0.6f + _level * 0.4f : _level * 0.88f + lvl * 0.12f;

        // battito: energia dei bassi molto sopra la media recente
        float bassNow = (_bands[0] + _bands[1] + _bands[2] + _bands[3]) / 4f;
        if (bassNow > _bassAvg * 1.35f + 0.08f && bassNow > 0.35f && now - _lastBeat > 0.22)
        {
            _lastBeat = now;
            _beatCount++;
        }
        _bassAvg = _bassAvg * 0.94f + bassNow * 0.06f;
        _flow += dt * (0.15 + 1.6 * _level);

        // VU meter: RMS breve (campioni dall'ultima analisi) in decibel rispetto alla media degli ultimi
        // secondi. La musica di oggi è molto compressa (pochi dB di escursione): così il volume medio sta a
        // metà barra e i colpi la riempiono, invece di restare sempre in cima.
        if (_accN > 0)
        {
            double rl = Math.Sqrt(_accL / _accN), rr = Math.Sqrt(_accR / _accN);
            double rm = Math.Sqrt((_accL + _accR) / (2.0 * _accN));
            _accL = _accR = 0;
            _accN = 0;
            if (rm < 0.0005)
            {
                _vuAvgDb = double.NaN; // silenzio: alla ripresa la media riparte dal nuovo livello
                _vu = _left = _right = Math.Max(0, _vu - (float)dt * 1.6f);
            }
            else
            {
                double db = 20 * Math.Log10(rm);
                _vuAvgDb = double.IsNaN(_vuAvgDb) ? db : _vuAvgDb + (db - _vuAvgDb) * Math.Min(1, dt / 3.0);
                float Rel(double v) => v < 0.0005 ? 0 : (float)Math.Clamp(0.45 + (20 * Math.Log10(v) - _vuAvgDb) / 10, 0, 1);
                float Smooth(float cur, float v) => v > cur ? v * 0.7f + cur * 0.3f : Math.Max(v, cur - (float)dt * 1.8f);
                _vu = Smooth(_vu, Rel(rm));
                _left = Smooth(_left, Rel(rl));
                _right = Smooth(_right, Rel(rr));
            }
        }
        _peak.Update(_vu, now, dt);
        _peakL.Update(_left, now, dt);
        _peakR.Update(_right, now, dt);

        float Avg(int a, int b) { float s = 0; for (int i = a; i < b; i++) s += _bands[i]; return s / (b - a); }
        _frame = new AudioFrame
        {
            Level = _level,
            Vu = _vu, Left = _left, Right = _right,
            Peak = _peak.Value, PeakLeft = _peakL.Value, PeakRight = _peakR.Value,
            Bass = Avg(0, 4), Mid = Avg(4, 10), Treble = Avg(10, 16),
            Bands = (float[])_bands.Clone(),
            LastBeat = _lastBeat, BeatCount = _beatCount, Flow = _flow
        };
    }

    /// <summary>Picco con tenuta: sale subito, resta fermo 0,6 s, poi ricade lentamente.</summary>
    private sealed class PeakHold
    {
        private double _since;
        public float Value { get; private set; }

        public void Update(float level, double now, double dt)
        {
            if (level >= Value) { Value = level; _since = now; }
            else if (now - _since > 0.6) Value = Math.Max(level, Value - (float)(dt * 0.8));
        }
    }

    /// <summary>FFT radix-2 in place.</summary>
    private static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            float wr = (float)Math.Cos(ang), wi = (float)Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    float xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - xr; im[b] = im[a] - xi;
                    re[a] += xr; im[a] += xi;
                    float t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                }
            }
        }
    }

    public void Dispose() => Stop();
}
