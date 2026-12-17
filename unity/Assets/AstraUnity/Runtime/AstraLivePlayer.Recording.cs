using System;
using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace AstraUnity
{
    public sealed partial class AstraLivePlayer
    {
        Take take;
        AstraAudioTap audioTap;
        string recordNotice;
        float noticeEnd, checkDiskAt;
        GUIStyle recordStyle;
        readonly System.Collections.Generic.List<Process> exports = new System.Collections.Generic.List<Process>();

        void Notice(string value)
        {
            recordNotice = value;
            noticeEnd = Time.realtimeSinceStartup + 6;
            Debug.Log("[F2] " + value);
        }

        static string FindEncoder(string python)
        {
            string path = Environment.GetEnvironmentVariable("DOLLFIGHT_FFMPEG");
            if (File.Exists(path)) return path;
            path = Path.Combine(Path.GetDirectoryName(python), "ffmpeg.exe");
            if (File.Exists(path)) return path;
            foreach (var part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                path = Path.Combine(part.Trim('"'), "ffmpeg.exe");
                if (File.Exists(path)) return path;
            }
            throw new FileNotFoundException("Missing ffmpeg.exe");
        }

        void UpdateRecording()
        {
            for (int i = exports.Count - 1; i >= 0; --i)
                if (exports[i].HasExited)
                {
                    Notice(exports[i].ExitCode == 0 ? "Saved   Recordings / mapping.mp4" : "Export failed - check export.log");
                    exports[i].Dispose(); exports.RemoveAt(i);
                }
            if (Input.GetKeyDown(KeyCode.F2))
            {
                if (take == null)
                {
                    try
                    {
                        string root = ProjectRoot(), python = PipelinePython();
                        string post = Path.Combine(TrackingFolder(root), "export_depth.py");
                        if (!File.Exists(post) || !File.Exists(python)) throw new IOException("Missing recording tools");
                        string folder = Path.Combine(root, "Recordings", DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
                        if (!Take.HasSpace(folder)) throw new IOException("Low disk space");
                        take = new Take(folder, python, post, FindEncoder(python));
                        StartCoroutine(RecordComposedFrames(take));
                        Debug.Log("[F2] Recording to " + folder);
                    }
                    catch (Exception e) { Notice("F2 failed - " + e.Message); }
                }
                else take.Stop();
            }
            if (take == null) return;
            if (!take.stopping && Time.realtimeSinceStartup >= checkDiskAt)
            {
                checkDiskAt = Time.realtimeSinceStartup + 1;
                if (!Take.HasSpace(take.folder)) { take.lowDisk = true; take.Stop(); }
            }
            if (take.error != null) take.Stop();
            if (take.stopping)
            {
                DetachAudio();
                if (take.Complete()) FinishTake();
            }
            else if (game != null && game.MainCamera != null && audioTap == null &&
                     game.MainCamera.GetComponent<AudioListener>() != null)
            {
                audioTap = game.MainCamera.gameObject.AddComponent<AstraAudioTap>();
                audioTap.sink = take.Mix;
            }
        }

        IEnumerator RecordComposedFrames(Take active)
        {
            var wait = new WaitForEndOfFrame();
            while (active == take && !active.stopping)
            {
                yield return wait;
                if (active != take || active.stopping) yield break;
                try { active.Grab(this); }
                catch (Exception e) { active.error = e.ToString(); }
            }
        }

        void DetachAudio()
        {
            if (audioTap == null) return;
            audioTap.sink = null;
            Destroy(audioTap); audioTap = null;
        }

        void CloseRecording()
        {
            if (take == null) return;
            take.Stop(); DetachAudio();
            AsyncGPUReadback.WaitAllRequests();
            take.Complete(true);
            FinishTake();
        }

        void FinishTake()
        {
            var done = take; take = null;
            try
            {
                done.Dispose();
                if (done.error != null) { Notice("F2 error - see recording.log"); return; }
                // The camera cleanup sweeps python.exe. Keep exports alive across
                // camera restarts and ordinary player exit.
                var windowless = Path.Combine(Path.GetDirectoryName(done.python), "pythonw.exe");
                exports.Add(Process.Start(new ProcessStartInfo(File.Exists(windowless) ? windowless : done.python,
                    "-B \"" + done.post + "\" \"" + done.folder + "\" \"" + done.ffmpeg + "\"") {
                        UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = done.folder }));
                Notice((done.lowDisk ? "Low disk - " : "") + "Saved - exporting " + Path.GetFileName(done.folder));
            }
            catch (Exception e) { Notice("F2 export - " + e.Message); }
        }

        void DrawRecording()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (take == null && (string.IsNullOrEmpty(recordNotice) || Time.realtimeSinceStartup > noticeEnd)) return;
            var old = GUI.matrix; var color = GUI.color; int depth = GUI.depth;
            GUI.matrix = Matrix4x4.identity; GUI.depth = -9000;
            if (recordStyle == null) recordStyle = new GUIStyle(GUI.skin.label) {
                alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            recordStyle.fontSize = Mathf.Clamp(Screen.height / 66, 13, 20);
            string s = take == null ? recordNotice : take.stopping ? "F2  Saving…" : take.Badge;
            float width = Mathf.Min(Screen.width - 12, recordStyle.CalcSize(new GUIContent(s)).x + 26);
            var box = new Rect(8, Screen.height - recordStyle.fontSize - 22, width, recordStyle.fontSize + 12);
            GUI.color = new Color(0, 0, 0, .78f); GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            recordStyle.normal.textColor = take == null ? Color.white : new Color(1, .76f, .58f);
            GUI.Label(box, s, recordStyle);
            GUI.depth = depth; GUI.matrix = old; GUI.color = color;
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long value);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long value);
#endif
        static long ReadClock()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            QueryPerformanceCounter(out long value); return value;
#else
            return System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        }
        static long ClockHz()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            QueryPerformanceFrequency(out long value); return value;
#else
            return System.Diagnostics.Stopwatch.Frequency;
#endif
        }

        // One SDK reader frame per slot. Read both sides of the write fence.
        sealed class DepthMap : IDisposable
        {
            public const int Bytes = 640 * 480 * 2;
            const int Stride = Bytes + 32;
            string session;
            IntPtr mapping, view;
            public byte[] Read(SkeletonFrame f, RecordedPlayer p)
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                if (session != f.session)
                {
                    Dispose(); session = f.session;
                    mapping = OpenFileMappingW(4, false, @"Local\DollFightDepth_" + session);
                    if (mapping != IntPtr.Zero) view = MapViewOfFile(mapping, 4, 0, 0, (UIntPtr)(Stride * 8));
                }
                if (view == IntPtr.Zero) return null;
                IntPtr slot = IntPtr.Add(view, (int)(f.sequence % 8) * Stride);
                long key = f.sequence + 1;
                if (Marshal.ReadInt64(slot) != key || Marshal.ReadInt32(slot, 20) != f.sourceFrame) return null;
                Thread.MemoryBarrier();
                long stamp = Marshal.ReadInt64(slot, 8);
                int index = Marshal.ReadInt32(slot, 16);
                byte[] bytes = ArrayPool<byte>.Shared.Rent(Bytes);
                Marshal.Copy(IntPtr.Add(slot, 32), bytes, 0, Bytes);
                Thread.MemoryBarrier();
                if (Marshal.ReadInt64(slot) == key)
                {
                    p.depthQpc = stamp; p.depthIndex = index;
                    return bytes;
                }
                ArrayPool<byte>.Shared.Return(bytes);
#endif
                return null;
            }
            public void Dispose()
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                if (view != IntPtr.Zero) UnmapViewOfFile(view);
                if (mapping != IntPtr.Zero) CloseHandle(mapping);
#endif
                view = mapping = IntPtr.Zero;
            }
        }

        [Serializable] sealed class RecordedPlayer
        {
            public string character;
            public bool tracked, haveBodyFrame;
            public float gain, ageMs;
            public Vector2 step;
            public SkeletonFrame body;
            public Vector3[] avatar;
            public int depthIndex = -1;
            public long depthQpc, depthOffset = -1;
            [NonSerialized] public byte[] raw;
        }
        [Serializable] sealed class Sample
        {
            public int index, unityFrame;
            public long qpc;
            public float gap;
            public RecordedPlayer[] players = new RecordedPlayer[2];
            [NonSerialized] public byte[] rgba;
            public void Release()
            {
                if (rgba != null) ArrayPool<byte>.Shared.Return(rgba);
                foreach (var p in players) if (p?.raw != null) ArrayPool<byte>.Shared.Return(p.raw);
            }
        }

        sealed class Take : IDisposable
        {
            readonly BlockingCollection<Sample> queue = new BlockingCollection<Sample>(6);
            readonly RenderTexture[] targets = new RenderTexture[3];
            readonly bool[] busy = new bool[3];
            readonly DepthMap[] maps = {new DepthMap(),new DepthMap()};
            readonly string[] labels = {"WAIT","WAIT"};
            readonly int width, height, bytes;
            readonly long start, hz;
            readonly int rate;
            readonly Process encoder;
            readonly Task writer;
            readonly Task<string> diagnostics;
            readonly ConcurrentQueue<(long at, int channels, byte[] data)> sound = new ConcurrentQueue<(long,int,byte[])>();
            public readonly string folder, python, post, ffmpeg;
            public volatile bool stopping;
            public volatile string error;
            public bool lowDisk;
            int pending, last = -1, total, dropped;
            const int Fps = 30;
            public string Badge => "F2  REC " + TimeSpan.FromSeconds((ReadClock()-start)/(double)hz).ToString(@"mm\:ss")
                + "    P1 " + labels[0] + "   P2 " + labels[1];
            public static bool HasSpace(string folder)
            {
                try { return new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace > 1600L * 1024 * 1024; }
                catch { return true; }
            }
            public Take(string folder, string python, string post, string ffmpeg)
            {
                if (!SystemInfo.supportsAsyncGPUReadback) throw new NotSupportedException("GPU readback unavailable");
                this.folder = folder; this.python = python; this.post = post; this.ffmpeg = ffmpeg;
                Directory.CreateDirectory(folder);
                float scale = Mathf.Min(1f, 1920f / Screen.width, 1080f / Screen.height);
                width = Mathf.Max(2, (int)(Screen.width*scale) & ~1);
                height = Mathf.Max(2, (int)(Screen.height*scale) & ~1);
                bytes = width * height * 4;
                rate = AudioSettings.outputSampleRate;
                string flip = SystemInfo.graphicsUVStartsAtTop ? "" : "-vf vflip";
                encoder = Process.Start(new ProcessStartInfo(ffmpeg,
                    $"-hide_banner -nostdin -loglevel error -f rawvideo -pixel_format rgba -video_size {width}x{height} -framerate {Fps} -i pipe:0 {flip} -an -c:v libx264 -preset ultrafast -threads 4 -crf 16 -pix_fmt yuv420p -g 30 -movflags +frag_keyframe+empty_moov game-video.mp4") {
                    WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardError = true });
                diagnostics = encoder.StandardError.ReadToEndAsync();
                for (int i=0; i<targets.Length; ++i)
                {
                    targets[i] = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                    targets[i].Create();
                }
                hz = ClockHz(); start = ReadClock();
                writer = Task.Run(Write);
            }

            public void Mix(float[] data, int channels)
            {
                if (stopping || sound.Count > 256) return;
                long at = ReadClock();
                byte[] bytes = new byte[data.Length*4];
                Buffer.BlockCopy(data,0,bytes,0,bytes.Length);
                sound.Enqueue((at,channels,bytes));
            }

            public void Grab(AstraLivePlayer owner)
            {
                long now = ReadClock();
                int at = (int)((now-start)*Fps/hz);
                if (last >= at || stopping) return;
                int slot = Array.FindIndex(busy, value => !value);
                if (slot < 0 || queue.Count >= 6) { dropped++; return; }
                last = at;
                var game = owner.game;
                var s = new Sample { qpc=now, index=at, unityFrame=Time.frameCount,
                    gap = game != null && game.LiveMode ? game.CurrentFrame?.distance ?? -1f : -1f };
                for (int i=0; i<2; i++)
                {
                    var p = s.players[i] = new RecordedPlayer();
                    var rig = live[i];
                    if (rig != null && rig.receiver != null && rig.receiver.IsReceiving && rig.receiver.AgeSeconds < .25)
                    {
                        p.body = rig.receiver.LatestFrame;
                        p.haveBodyFrame = true;
                        p.ageMs = (float)(1000*rig.receiver.AgeSeconds);
                        p.tracked = rig.Tracked; p.step = rig.StationStep;
                        p.raw = maps[i].Read(p.body,p);
                    }
                    labels[i] = p.raw != null ? "DEPTH" : p.body?.bodies?.Length > 0 ? "JOINTS" : "WAIT";
                    if (game == null || !game.Ready || game.Actors == null || game.Actors.Length <= i) continue;
                    var bones = game.Actors[i]?.Bones;
                    if (bones == null) continue;
                    p.avatar = new Vector3[bones.Length];
                    for (int b=0;b<bones.Length;b++) if (bones[b]!=null) p.avatar[b]=bones[b].position;
                    var c = game.SelectedCharacter(i);
                    p.character = c?.displayName; p.gain = c?.combatProfile?.stepMultiplier ?? 0f;
                }
                if (targets[slot].width != Screen.width || targets[slot].height != Screen.height)
                {
                    targets[slot].Release(); targets[slot].width=Screen.width; targets[slot].height=Screen.height;
                    targets[slot].Create();
                }
                ScreenCapture.CaptureScreenshotIntoRenderTexture(targets[slot]);
                RenderTexture source = targets[slot];
                if (source.width != width || source.height != height)
                {
                    source=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
                    Graphics.Blit(targets[slot],source);
                }
                busy[slot]=true; pending++;
                AsyncGPUReadback.Request(source,0,TextureFormat.RGBA32,request => {
                    busy[slot]=false; pending--;
                    if (source!=targets[slot]) RenderTexture.ReleaseTemporary(source);
                    if (request.hasError) { s.Release(); dropped++; return; }
                    s.rgba=ArrayPool<byte>.Shared.Rent(bytes);
                    NativeArray<byte>.Copy(request.GetData<byte>(),0,s.rgba,0,bytes);
                    if (queue.IsAddingCompleted || !queue.TryAdd(s)) { s.Release(); dropped++; }
                });
            }

            void Write()
            {
                var previous = new RecordedPlayer[2];
                byte[] lastPixels = null;
                int written = 0;
                try
                {
                    using var json = new StreamWriter(Path.Combine(folder,"frames.jsonl"));
                    using var raw = new FileStream(Path.Combine(folder,"depth.d16"),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
                    using var pcm = new BinaryWriter(File.Create(Path.Combine(folder,"mix.bin")));
                    using var stream = encoder.StandardInput.BaseStream;
                    void Drain()
                    {
                        while (sound.TryDequeue(out var block))
                        {
                            pcm.Write(block.at); pcm.Write(block.channels); pcm.Write(block.data.Length);
                            pcm.Write(block.data);
                        }
                    }
                    File.WriteAllText(Path.Combine(folder,"take.json"),
                        $"{{\"fps\":{Fps},\"start\":{start},\"hz\":{hz},\"audioRate\":{rate},\"width\":{width},\"height\":{height}}}");
                    foreach (var s in queue.GetConsumingEnumerable())
                    {
                        try
                        {
                            if (s.index < written) continue;
                            for (int i=0; i<2; ++i)
                            {
                                var p=s.players[i]; var prev=previous[i];
                                if (p.raw==null) continue;
                                if (prev!=null && prev.depthQpc==p.depthQpc && prev.body.session==p.body.session)
                                    p.depthOffset=prev.depthOffset;
                                else
                                {
                                    p.depthOffset=raw.Position;
                                    using var compressed=new DeflateStream(raw,System.IO.Compression.CompressionLevel.Fastest,true);
                                    compressed.Write(p.raw,0,DepthMap.Bytes);
                                }
                                previous[i]=p;
                            }
                            while (written<s.index) { stream.Write(lastPixels??s.rgba,0,bytes); written++; }
                            stream.Write(s.rgba,0,bytes); written++;
                            json.WriteLine(JsonUtility.ToJson(s));
                            if (lastPixels!=null) ArrayPool<byte>.Shared.Return(lastPixels);
                            lastPixels=s.rgba; s.rgba=null;
                            Drain();
                            if (written%30==1) { json.Flush(); raw.Flush(); }
                        }
                        finally { s.Release(); }
                    }
                    if (written==0) throw new IOException("No frames captured");
                    while (written<total) { stream.Write(lastPixels,0,bytes); written++; }
                    Drain();
                    stream.Close();
                    if (!encoder.WaitForExit(15000) || encoder.ExitCode!=0) throw new IOException("Video encoder failed");
                }
                catch (Exception e) { error=e.ToString(); }
                finally
                {
                    if (lastPixels!=null) ArrayPool<byte>.Shared.Return(lastPixels);
                    if (!encoder.HasExited) { try { encoder.StandardInput.Close(); } catch {} }
                }
            }
            public void Stop()
            {
                if (stopping) return;
                total=Math.Max(last+1,(int)Math.Ceiling((ReadClock()-start)*Fps/(double)hz));
                stopping=true;
            }
            public bool Complete(bool force=false)
            {
                if (pending!=0 && !force) return false;
                if (!queue.IsAddingCompleted) queue.CompleteAdding();
                if (force) writer.Wait();
                return writer.IsCompleted;
            }
            public void Dispose()
            {
                foreach (var map in maps) map.Dispose();
                foreach (var rt in targets) { rt.Release(); UnityEngine.Object.Destroy(rt); }
                while (queue.TryTake(out var s)) s.Release();
                if (!encoder.HasExited) { try { encoder.Kill(); } catch {} }
                string diag = diagnostics.IsCompletedSuccessfully ? diagnostics.Result : "";
                encoder.Dispose();
                File.WriteAllText(Path.Combine(folder,"recording.log"), $"Frames {total}   busy/dropped {dropped}\n{error}\n{diag}");
            }
        }
    }
}
