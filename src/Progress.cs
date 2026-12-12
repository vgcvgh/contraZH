using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace ContraDevSync
{
    public sealed class UpdateProgress
    {
        public string Stage, Detail;
        public long Completed;
        public long? Total;
        public double? BytesPerSecond, SecondsRemaining;
        public bool IsDownload;
        public int? Percent { get { return Total.HasValue && Total.Value > 0 ? (int?)Math.Min(100, Math.Max(0, Math.Floor(100.0 * Completed / Total.Value))) : null; } }
    }

    // A scope follows the background update task, without changing CLI transport interfaces.
    public sealed class ProgressScope : IDisposable
    {
        static readonly AsyncLocal<Action<UpdateProgress>> current = new AsyncLocal<Action<UpdateProgress>>();
        readonly Action<UpdateProgress> previous;
        public ProgressScope(Action<UpdateProgress> report) { previous = current.Value; current.Value = report; }
        public static void Report(UpdateProgress value) { var report = current.Value; if (report != null) report(value); }
        public static Action<UpdateProgress> Capture() { return current.Value; }
        public static void Stage(string name, long completed = 0, long? total = null)
        { Report(new UpdateProgress { Stage = name, Completed = completed, Total = total }); }
        public void Dispose() { current.Value = previous; }
    }

    public sealed class DownloadMeter
    {
        readonly Queue<Tuple<double, long>> samples = new Queue<Tuple<double, long>>();
        double lastTime;
        long lastBytes;
        public DownloadMeter() { samples.Enqueue(Tuple.Create(0.0, 0L)); }
        public UpdateProgress Sample(long bytes, long? total, double seconds)
        {
            if (bytes < lastBytes || seconds < lastTime || seconds < 0) throw new ArgumentOutOfRangeException();
            lastBytes = bytes; lastTime = seconds;
            while (samples.Count > 1 && seconds - samples.Peek().Item1 > 5) samples.Dequeue();
            var start = samples.Peek(); double elapsed = seconds - start.Item1;
            double? speed = elapsed >= 0.5 ? (double?)(Math.Max(0, bytes - start.Item2) / elapsed) : null;
            samples.Enqueue(Tuple.Create(seconds, bytes));
            return new UpdateProgress {
                Stage = "Downloading update", IsDownload = true, Completed = bytes,
                Total = total.HasValue && total.Value > 0 ? total : null, BytesPerSecond = speed,
                SecondsRemaining = total.HasValue && total.Value >= bytes && speed > 0 ? (double?)((total.Value - bytes) / speed.Value) : null
            };
        }
        public static string Size(long value) { return (value / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB"; }
        public static string Eta(double? seconds)
        {
            if (!seconds.HasValue || double.IsInfinity(seconds.Value) || double.IsNaN(seconds.Value)) return "Calculating...";
            var n = (long)Math.Ceiling(Math.Max(0, seconds.Value));
            return n >= 3600 ? string.Format("~{0}h {1:00}m", n / 3600, n % 3600 / 60) : n >= 60 ? string.Format("~{0}m {1:00}s", n / 60, n % 60) : "~" + n + "s";
        }
    }
}
