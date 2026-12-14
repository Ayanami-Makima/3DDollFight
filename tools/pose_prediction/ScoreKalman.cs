using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using AstraUnity;
using UnityEngine;

// Replay eight- or sixteen-sample windows through the same class as the live receiver.
// Input: window,t, then 19 (status,x,y,z) groups in SDK order, in millimetres.
// Output: window,horizon, then 19 xyz groups in millimetres. No headers.
// --stream instead treats a window id as one continuous subject, and emits
// (zero-based input row, age in ms, xyz...) for combat at 0 and display at 16 ms.
internal sealed class ScoreKalman
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    readonly AstraPoseEstimator filter;
    readonly PoseResidualMlp model;
    readonly bool integrated, stream, allHorizons;
    readonly SkeletonBody[] history = new SkeletonBody[PoseResidualMlp.LongFrames];
    readonly double[] times = new double[PoseResidualMlp.LongFrames];
    readonly SkeletonBody[] shortHistory = new SkeletonBody[PoseResidualMlp.Frames];
    readonly double[] shortTimes = new double[PoseResidualMlp.Frames];
    readonly Vector3[] future = new Vector3[PoseResidualMlp.Horizons * PoseResidualMlp.Joints];
    bool benchmark;

    ScoreKalman(string modelPath, bool benchmark, bool integrated, bool stream, bool allHorizons, bool rawV2)
    {
        this.integrated = integrated || stream;
        this.stream = stream;
        this.allHorizons = allHorizons;
        if (modelPath != null) model = new PoseResidualMlp(modelPath) { Stabilize = !rawV2 };
        filter = new AstraPoseEstimator(this.integrated ? model : null);
        this.benchmark = benchmark;
        for (int t = 0; t < history.Length; t++)
        {
            var body = new SkeletonBody { id = 1, status = 2, joints = new SkeletonJoint[19] };
            for (int j = 0; j < 19; j++) body.joints[j] = new SkeletonJoint { type = j };
            history[t] = body;
            if (t < shortHistory.Length) shortHistory[t] = body;
        }
    }

    static int Main(string[] args)
    {
        if (args.Length < 2 || args.Length > 8)
        {
            Console.Error.WriteLine("Usage: ScoreKalman INPUT.csv OUTPUT.csv [MODEL.bin] [--raw-v2] [--benchmark] [--integrated] [--all-horizons | --stream]");
            return 2;
        }
        string modelPath = null;
        bool benchmark = false, integrated = false, stream = false, allHorizons = false, rawV2 = false;
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--benchmark") benchmark = true;
            else if (args[i] == "--integrated") integrated = true;
            else if (args[i] == "--stream") stream = true;
            else if (args[i] == "--all-horizons") allHorizons = true;
            else if (args[i] == "--raw-v2") rawV2 = true;
            else if (modelPath == null && !args[i].StartsWith("--", StringComparison.Ordinal)) modelPath = args[i];
            else
            {
                Console.Error.WriteLine("Unexpected argument: " + args[i]);
                return 2;
            }
        }
        if ((benchmark || integrated) && modelPath == null)
        {
            Console.Error.WriteLine("--benchmark and --integrated require MODEL.bin.");
            return 2;
        }
        if ((stream && allHorizons) || (benchmark && (stream || integrated)))
        {
            Console.Error.WriteLine("--stream cannot combine with --all-horizons; --benchmark requires standalone inference.");
            return 2;
        }
        string output = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var scorer = new ScoreKalman(modelPath, benchmark, integrated, stream, allHorizons, rawV2);
            using (var writer = new StreamWriter(temporary)) scorer.Score(File.ReadLines(args[0]), writer);
            File.Move(temporary, output, true);
            return 0;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    void Score(System.Collections.Generic.IEnumerable<string> rows, StreamWriter writer)
    {
        int window = 0, samples = 0, line = 0;
        double previousTime = double.NegativeInfinity;
        foreach (string row in rows)
        {
            line++;
            string[] values = row.Split(',');
            if (values.Length != 78) throw new InvalidDataException($"Line {line} needs 78 columns.");
            int next = int.Parse(values[0], Invariant);
            if (samples == 0 || next != window)
            {
                if (!stream && samples != 0) WriteWindow(writer, window, samples);
                filter.Reset();
                window = next;
                samples = 0;
                previousTime = double.NegativeInfinity;
            }
            double time = double.Parse(values[1], Invariant);
            if (!double.IsFinite(time) || time <= previousTime)
                throw new InvalidDataException($"Invalid sample time at line {line}.");
            previousTime = time;
            if (!stream && samples >= history.Length) throw new InvalidDataException($"Window {window} exceeds {history.Length} samples.");
            int slot = stream ? 0 : samples;
            var body = history[slot];
            times[slot] = time;
            for (int i = 0; i < body.joints.Length; i++)
            {
                var joint = body.joints[i];
                int column = 2 + i * 4;
                float status = float.Parse(values[column], Invariant);
                if (status != 0f && status != 1f && status != 2f)
                    throw new InvalidDataException($"Invalid status at line {line}, joint {i}.");
                joint.status = (int)status;
                if (joint.status == 0) { joint.position = Vector3.zero; continue; }
                joint.position = new Vector3(float.Parse(values[column + 1], Invariant),
                    float.Parse(values[column + 2], Invariant), float.Parse(values[column + 3], Invariant));
            }
            if (model == null || integrated) filter.Observe(body, time);
            if (stream)
            {
                WritePose(writer, line - 1, 0, filter.Sample(0, false));
                WritePose(writer, line - 1, 16, filter.Sample(.016, true));
            }
            samples++;
        }
        if (!stream && samples != 0) WriteWindow(writer, window, samples);
    }

    void WriteWindow(StreamWriter writer, int window, int samples)
    {
        if (samples != shortHistory.Length && samples != history.Length)
            throw new InvalidDataException($"Window {window} has {samples} samples; expected {shortHistory.Length} or {history.Length}.");
        bool standaloneMlp = model != null && !integrated;
        if (standaloneMlp)
        {
            bool useShort = samples == shortHistory.Length;
            if (useShort) Array.Copy(times, shortTimes, samples);
            var input = useShort ? shortHistory : history;
            var stamps = useShort ? shortTimes : times;
            if (benchmark)
            {
                const int repetitions = 4000;
                for (int i = 0; i < 256; i++) model.Predict(input, stamps, future);
                var clock = Stopwatch.StartNew();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < repetitions; i++) model.Predict(input, stamps, future);
                clock.Stop();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Console.Error.WriteLine($"C# features and MLP per warm {samples}-frame window ({repetitions} repetitions): " +
                    (clock.Elapsed.TotalMilliseconds / repetitions).ToString("G5", Invariant) + $" ms, {allocated} bytes allocated total");
                benchmark = false;
            }
            model.Predict(input, stamps, future);
        }
        for (int horizon = allHorizons ? 0 : 2; horizon <= 3; horizon++)
        {
            var prediction = !standaloneMlp ? filter.Sample(horizon / 30.0, false) : null;
            WritePose(writer, window, horizon, prediction, standaloneMlp);
        }
    }

    void WritePose(StreamWriter writer, int index, int horizon, SkeletonBody prediction, bool standaloneMlp = false)
    {
        writer.Write(index.ToString(Invariant));
        writer.Write(',');
        writer.Write(horizon.ToString(Invariant));
        for (int i = 0; i < PoseResidualMlp.Joints; i++)
        {
            var joint = prediction?.joints[i];
            if (!standaloneMlp && (joint == null || joint.status == 0)) { writer.Write(",NaN,NaN,NaN"); continue; }
            Vector3 point = !standaloneMlp ? joint.position : future[horizon * PoseResidualMlp.Joints + i];
            writer.Write(',');
            writer.Write(point.x.ToString("R", Invariant));
            writer.Write(',');
            writer.Write(point.y.ToString("R", Invariant));
            writer.Write(',');
            writer.Write(point.z.ToString("R", Invariant));
        }
        writer.WriteLine();
    }
}
