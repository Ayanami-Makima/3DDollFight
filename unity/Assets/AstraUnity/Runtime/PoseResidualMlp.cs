using System;
using System.IO;
using UnityEngine;

namespace AstraUnity
{
    /// <summary>
    /// Real-time C# inference for DCT-Manifold-siMLPe: SO(2) body-centric canonicalization,
    /// bilateral anatomical symmetry, causal DCT-II motion features, context-gated residuals
    /// and hierarchical S^2 reconstruction. Supports both original and V2 weight layouts.
    /// </summary>
    public sealed class PoseResidualMlp
    {
        public const int Frames = 8, LongFrames = 16, Joints = 19, DctModes = 4;
        public const int MotDim = 22, CtxDim = 24, Hidden = 64, Horizons = 4;
        public const int ParameterCount = (MotDim + CtxDim + 1 + Horizons) * Hidden + CtxDim * Horizons;
        public const int ExpectedByteCount = sizeof(float) * ParameterCount;
        const int LegacyMotDim = 14, LegacyCtxDim = 16, LegacyHidden = 32, LegacyHorizons = 2;
        public const int LegacyExpectedByteCount =
            sizeof(float) * (LegacyMotDim + LegacyCtxDim + 1 + LegacyHorizons) * LegacyHidden;
        public const string DefaultResourcePath = "DollFight/PosePrediction/pose-mlp";
        public bool IsV2 { get; }
        public bool Stabilize { get; set; } = true;
        public bool UsesStabilization => IsV2 && Stabilize;
        readonly Vector3[] trend = new Vector3[Joints];
        readonly float[] trendGain = new float[Joints], trendAge = new float[Joints];

        const int RootJoint = 9;
        const float ResidualCap = .30f;

        static readonly int[] Parent = { 18, 8, 1, 2, 16, 1, 5, 17, 9, -1, 9, 10, 11, 9, 13, 14, 3, 6, 1 };
        static readonly int[] ParentSafe = { 18, 8, 1, 2, 16, 1, 5, 17, 9, 9, 9, 10, 11, 9, 13, 14, 3, 6, 1 };
        static readonly int[] RootFirst = { 9, 8, 1, 18, 0, 2, 3, 16, 4, 5, 6, 17, 7, 10, 11, 12, 13, 14, 15 };
        static readonly int[] Mirror = { 0, 1, 5, 6, 7, 2, 3, 4, 8, 9, 13, 14, 15, 10, 11, 12, 17, 16, 18 };
        static readonly int[] LimbRoot = { -1, -1, -1, 2, 2, -1, 5, 5, -1, -1, -1, 10, 10, -1, 13, 13, 2, 5, -1 };
        static readonly float[] RestY = { 1f, 1f, 0f, -1f, -1f, 0f, -1f, -1f, 1f, 0f, 0f, -1f, -1f, 0f, -1f, -1f, -1f, -1f, 1f };
        static readonly float[] DefaultLen = { .10f, .22f, .19f, .28f, .07f, .19f, .28f, .07f, .16f, 0f, .14f, .41f, .40f, .14f, .41f, .40f, .25f, .25f, .11f };
        static readonly float[] GroupTrunk = { 1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 1f };
        static readonly float[] GroupProx = { 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f };
        static readonly float[] GroupMid = { 0f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f };
        static readonly float[] GroupDist = { 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 1f, 1f, 0f };
        static readonly float[,] DctBasis = BuildDctBasis(Frames);
        static readonly float[,] LongDctBasis = BuildDctBasis(LongFrames);

        readonly float[] wMot, wCtx, bCtx, vOut, wConfidence;
        readonly int motionFeatures, contextFeatures, channels, heads;

        // Pre-allocated scratch buffers so warm inference allocates zero GC memory.
        readonly float[] motBuf = new float[MotDim], ctxBuf = new float[CtxDim], zBuf = new float[Hidden];
        readonly float[,,] residual = new float[Horizons, Joints, 3];
        readonly Vector3[,] rel = new Vector3[Frames, Joints];
        readonly Vector3[,] carried = new Vector3[Frames, Joints];
        readonly Vector3[,] bodyCarried = new Vector3[Frames, Joints];
        readonly Vector3[,] localBone = new Vector3[Frames, Joints];
        readonly Vector3[,] dctPelvis = new Vector3[DctModes, Joints];
        readonly Vector3[,] dctLocal = new Vector3[DctModes, Joints];
        readonly Vector3[,] longDelta = new Vector3[LongFrames, Joints];
        readonly Vector3[,] dctLong = new Vector3[DctModes, Joints];
        readonly int[] earlySeenCount = new int[Joints];
        readonly Vector3[] velocity = new Vector3[Joints];
        readonly bool[,] vis = new bool[Frames, Joints];
        readonly Vector3[] anchor = new Vector3[Joints];
        readonly Vector3[] anchorCameraMm = new Vector3[Joints];
        readonly float[] rawBoneLen = new float[Joints], boneLen = new float[Joints], obsGate = new float[Joints];
        readonly int[] firstSeen = new int[Joints], lastSeen = new int[Joints];
        readonly Vector3[,] pred = new Vector3[Horizons, Joints];

        static float[,] BuildDctBasis(int frames)
        {
            var basis = new float[DctModes, frames];
            for (int k = 0; k < DctModes; k++)
            {
                double weight = k == 0 ? Math.Sqrt(1.0 / frames) : Math.Sqrt(2.0 / frames);
                for (int t = 0; t < frames; t++)
                    basis[k, t] = (float)(weight * Math.Cos(Math.PI * (2 * t + 1) * k / (2.0 * frames)));
            }
            return basis;
        }

        public PoseResidualMlp(string path) : this(File.OpenRead(
            string.IsNullOrEmpty(path) ? throw new ArgumentException("Expected model path.", nameof(path)) : path))
        {
        }

        public PoseResidualMlp(byte[] weights) : this(new MemoryStream(
            weights ?? throw new ArgumentNullException(nameof(weights)), writable: false))
        {
        }

        public static byte[] TryLoadDefaultWeights()
        {
            var asset = Resources.Load<TextAsset>(DefaultResourcePath);
            return asset != null ? asset.bytes : null;
        }

        public static PoseResidualMlp TryLoadDefault()
        {
            byte[] weights = TryLoadDefaultWeights();
            return weights != null ? new PoseResidualMlp(weights) : null;
        }

        PoseResidualMlp(Stream stream)
        {
            using var reader = new BinaryReader(stream);
            IsV2 = stream.Length == ExpectedByteCount;
            if (!IsV2 && stream.Length != LegacyExpectedByteCount)
                throw new InvalidDataException($"Expected {ExpectedByteCount} (V2) or {LegacyExpectedByteCount} (V1) bytes in the manifold MLP.");
            motionFeatures = IsV2 ? MotDim : LegacyMotDim;
            contextFeatures = IsV2 ? CtxDim : LegacyCtxDim;
            channels = IsV2 ? Hidden : LegacyHidden;
            heads = IsV2 ? Horizons : LegacyHorizons;
            wMot = ReadLayer(reader, motionFeatures * channels);
            wCtx = ReadLayer(reader, contextFeatures * channels);
            bCtx = ReadLayer(reader, channels);
            vOut = ReadLayer(reader, channels * heads);
            wConfidence = IsV2 ? ReadLayer(reader, CtxDim * Horizons) : null;
        }

        static float[] ReadLayer(BinaryReader reader, int length)
        {
            var layer = new float[length];
            for (int i = 0; i < length; i++)
            {
                layer[i] = reader.ReadSingle();
                if (!float.IsFinite(layer[i])) throw new InvalidDataException("Non-finite MLP weight.");
            }
            return layer;
        }

        /// <summary>True when joint <paramref name="jointIndex"/> was observed at least once in the last predicted window.</summary>
        public bool WasJointObserved(int jointIndex) =>
            (uint)jointIndex < Joints && firstSeen[jointIndex] >= 0;

        /// <summary>Copies the last window's pelvis-relative anchor pose in camera millimetres.</summary>
        public void CopyAnchorCameraMm(Vector3[] destination)
        {
            if (destination == null || destination.Length < Joints)
                throw new ArgumentException("Expected at least 19 joint slots.", nameof(destination));
            Array.Copy(anchorCameraMm, destination, Joints);
        }

        /// <summary>Eight or sixteen chronological SDK samples in mm. Returns pelvis-relative mm
        /// in SDK order for 0, 1, 2 and 3 frames ahead at 30 Hz. A 38-slot buffer requests only
        /// the last two heads. V1 uses the latest eight samples and interpolates the short heads.</summary>
        public void Predict(SkeletonBody[] history, double[] seconds, Vector3[] future)
        {
            if (history == null || seconds == null || future == null ||
                (history.Length != Frames && history.Length != LongFrames) || seconds.Length != history.Length ||
                (future.Length != Horizons * Joints && future.Length != LegacyHorizons * Joints))
                throw new ArgumentException("Expected 8 or 16 time-stamped body samples and 38 or 76 output positions.");
            if (IsV2)
                for (int t = 0; t < seconds.Length; t++)
                    if (!double.IsFinite(seconds[t]) || (t > 0 && seconds[t] <= seconds[t - 1]))
                        throw new ArgumentException("Expected finite, increasing timestamps.", nameof(seconds));
            int start = history.Length - Frames;

            // 1. Extract pelvis-relative observations in metres & sensor depth context.
            for (int j = 0; j < Joints; j++) { firstSeen[j] = -1; lastSeen[j] = -1; }
            double zSum = 0.0;
            int zCount = 0;
            for (int t = 0; t < Frames; t++)
            {
                var body = history[start + t];
                var root = body?.Joint(JointType.BaseSpine);
                bool rootOk = Visible(root);
                Vector3 rootMm = rootOk ? root.position : Vector3.zero;
                if (rootOk) { zSum += (double)(rootMm.z * .001f); zCount++; }
                for (int j = 0; j < Joints; j++)
                {
                    var joint = body?.Joint((JointType)j);
                    bool ok = rootOk && Visible(joint);
                    vis[t, j] = ok;
                    rel[t, j] = ok ? (joint.position - rootMm) * .001f : Vector3.zero;
                    if (ok)
                    {
                        if (firstSeen[j] < 0) firstSeen[j] = t;
                        lastSeen[j] = t;
                    }
                }
            }
            double zRoot = zCount > 0 ? Math.Clamp(zSum / zCount, 1.2, 4.5) : 2.2;
            float depthFactor = (float)Math.Clamp((zRoot / 2.2) * (zRoot / 2.2) - 1.0, -0.6, 2.5);

            // 2. Causal window bone-length estimation with contralateral anatomical symmetry.
            rawBoneLen[RootJoint] = 0f;
            for (int j = 0; j < Joints; j++)
            {
                if (j == RootJoint) continue;
                int p = Parent[j];
                double sum = 0.0;
                int count = 0;
                for (int t = 0; t < Frames; t++)
                {
                    if (!vis[t, j] || !vis[t, p]) continue;
                    float d = Norm(rel[t, j] - rel[t, p]);
                    if (d > .015f && d < .95f) { sum += d; count++; }
                }
                rawBoneLen[j] = count > 0 ? (float)(sum / count) : 0f;
            }
            for (int j = 0; j < Joints; j++)
                boneLen[j] = rawBoneLen[j] > 0f ? rawBoneLen[j] : rawBoneLen[Mirror[j]];

            // 3. Causal kinematic-tree carry-forward (forward + early backfill without startup jumps).
            bool anyRoot = firstSeen[RootJoint] >= 0;
            for (int idx = 0; idx < Joints; idx++)
            {
                int j = RootFirst[idx];
                if (j == RootJoint || firstSeen[j] < 0)
                {
                    for (int t = 0; t < Frames; t++) carried[t, j] = Vector3.zero;
                    continue;
                }
                int p = Parent[j];
                bool parentSeen = firstSeen[p] >= 0;
                float L = boneLen[j];
                int tFirst = firstSeen[j];
                carried[tFirst, j] = rel[tFirst, j];
                for (int t = tFirst + 1; t < Frames; t++)
                {
                    if (vis[t, j]) { carried[t, j] = rel[t, j]; continue; }
                    Vector3 cur = parentSeen ? carried[t - 1, j] + (carried[t, p] - carried[t - 1, p]) : carried[t - 1, j];
                    if (parentSeen && L > .015f)
                    {
                        Vector3 bone = cur - carried[t, p];
                        float norm = Norm(bone);
                        if (norm > 1e-6f) cur = carried[t, p] + bone * (L / norm);
                    }
                    carried[t, j] = cur;
                }
                for (int t = tFirst - 1; t >= 0; t--)
                {
                    Vector3 cur = parentSeen ? carried[t + 1, j] + (carried[t, p] - carried[t + 1, p]) : carried[t + 1, j];
                    if (parentSeen && L > .015f)
                    {
                        Vector3 bone = cur - carried[t, p];
                        float norm = Norm(bone);
                        if (norm > 1e-6f) cur = carried[t, p] + bone * (L / norm);
                    }
                    carried[t, j] = cur;
                }
            }

            // 4. SO(2) gravity-aligned body-centric canonicalization & bilateral mirror fallback.
            double latX = 0.0, latZ = 0.0;
            if (firstSeen[2] >= 0 && firstSeen[5] >= 0)
                for (int t = 0; t < Frames; t++)
                {
                    latX += (double)carried[t, 2].x - carried[t, 5].x;
                    latZ += (double)carried[t, 2].z - carried[t, 5].z;
                }
            if (firstSeen[10] >= 0 && firstSeen[13] >= 0)
                for (int t = 0; t < Frames; t++)
                {
                    latX += (double)carried[t, 10].x - carried[t, 13].x;
                    latZ += (double)carried[t, 10].z - carried[t, 13].z;
                }
            double latNorm = Math.Sqrt(latX * latX + latZ * latZ);
            float ux = latNorm > 1e-4 ? (float)(latX / latNorm) : 1f;
            float uz = latNorm > 1e-4 ? (float)(latZ / latNorm) : 0f;

            for (int t = 0; t < Frames; t++)
                for (int j = 0; j < Joints; j++)
                    bodyCarried[t, j] = firstSeen[j] >= 0 ? ToBody(carried[t, j], ux, uz) : Vector3.zero;

            for (int idx = 1; idx < Joints; idx++)
            {
                int j = RootFirst[idx];
                if (firstSeen[j] >= 0) continue;
                if (!anyRoot)
                {
                    for (int t = 0; t < Frames; t++) bodyCarried[t, j] = Vector3.zero;
                    continue;
                }
                int p = Parent[j], m = Mirror[j], mp = Parent[m];
                float L = boneLen[j] > .015f ? boneLen[j] : DefaultLen[j];
                Vector3 grav = new Vector3(0f, RestY[j] * L, 0f);
                bool canMirror = m != j && firstSeen[m] >= 0 && mp >= 0 && firstSeen[mp] >= 0;
                for (int t = 0; t < Frames; t++)
                {
                    if (canMirror)
                    {
                        Vector3 bm = bodyCarried[t, m] - bodyCarried[t, mp];
                        Vector3 refl = new Vector3(-bm.x, bm.y, bm.z);
                        Vector3 blend = RestY[j] != 0f ? .65f * refl + .35f * grav : refl;
                        float n = Norm(blend);
                        bodyCarried[t, j] = bodyCarried[t, p] + (n > 1e-6f ? blend * (L / n) : grav);
                    }
                    else bodyCarried[t, j] = bodyCarried[t, p] + grav;
                }
            }
            for (int j = 0; j < Joints; j++)
            {
                anchor[j] = bodyCarried[Frames - 1, j];
                anchorCameraMm[j] = FromBody(anchor[j], ux, uz) * 1000f;
            }

            // 5. Local bone trajectories & 4-mode causal DCT-II coefficients.
            for (int t = 0; t < Frames; t++)
            {
                localBone[t, RootJoint] = Vector3.zero;
                for (int j = 0; j < Joints; j++)
                    if (j != RootJoint) localBone[t, j] = bodyCarried[t, j] - bodyCarried[t, Parent[j]];
            }
            for (int k = 0; k < DctModes; k++)
            {
                for (int j = 0; j < Joints; j++)
                {
                    double px = 0.0, py = 0.0, pz = 0.0;
                    double lx = 0.0, ly = 0.0, lz = 0.0;
                    Vector3 ancP = anchor[j], ancL = localBone[Frames - 1, j];
                    for (int t = 0; t < Frames; t++)
                    {
                        double basis = DctBasis[k, t];
                        Vector3 dp = bodyCarried[t, j] - ancP;
                        Vector3 dl = localBone[t, j] - ancL;
                        px += basis * dp.x; py += basis * dp.y; pz += basis * dp.z;
                        lx += basis * dl.x; ly += basis * dl.y; lz += basis * dl.z;
                    }
                    dctPelvis[k, j] = new Vector3((float)px, (float)py, (float)pz);
                    dctLocal[k, j] = new Vector3((float)lx, (float)ly, (float)lz);
                }
            }

            bool hasLongWindow = IsV2 && history.Length == LongFrames;
            if (hasLongWindow) ComputeLongDct(history, ux, uz);

            // 6. Per-(joint, axis) equivariant motion & context-gated forward pass.
            double tEnd = seconds[start + Frames - 1];
            float cadence = (float)Math.Clamp(((tEnd - seconds[start]) / (7.0 / 30.0)) - 1.0, -0.5, 1.5);
            float camX = Math.Abs(uz), camZ = Math.Abs(ux);

            // Parent velocities are computed before their children, even for missing joints.
            for (int idx = 0; idx < Joints; idx++)
            {
                int j = RootFirst[idx];
                int p = Parent[j];
                int ps = ParentSafe[j];
                float cf = 0f;
                if (j != RootJoint && p != RootJoint)
                {
                    Vector3 b1 = localBone[Frames - 1, j], b0 = localBone[Frames - 1, p];
                    float n1 = Norm(b1), n0 = Norm(b0);
                    if (n1 > 1e-4f && n0 > 1e-4f)
                    {
                        double dot = (double)b1.x * b0.x + (double)b1.y * b0.y + (double)b1.z * b0.z;
                        cf = Mathf.Clamp((float)(dot / ((double)n1 * n0)), -1f, 1f);
                    }
                }

                int lr = LimbRoot[j];
                float extRatio = 0f, radOut = 0f;
                if (lr >= 0)
                {
                    double clen = lr == 2 ? (double)boneLen[3] + boneLen[16] + (j == 4 ? boneLen[4] : 0f)
                                : lr == 5 ? (double)boneLen[6] + boneLen[17] + (j == 7 ? boneLen[7] : 0f)
                                : lr == 10 ? (double)boneLen[11] + boneLen[12]
                                : (double)boneLen[14] + boneLen[15];
                    Vector3 span = anchor[j] - anchor[lr];
                    double dist = Norm(span);
                    if (clen > 0.10 && dist > 1e-4)
                    {
                        extRatio = (float)Math.Clamp(dist / clen, 0.0, 1.2);
                        Vector3 vTr = -dctPelvis[1, j];
                        double radDot = ((double)vTr.x * span.x + (double)vTr.y * span.y + (double)vTr.z * span.z) / dist;
                        radOut = (float)Math.Clamp(radDot * 12.0, -2.0, 2.0);
                    }
                }

                float miss;
                if (lastSeen[j] >= 0)
                {
                    double tSeen = seconds[start + lastSeen[j]];
                    miss = Mathf.Clamp(IsV2 ? (float)(tEnd - tSeen) : (float)tEnd - (float)tSeen, 0f, .5f);
                    obsGate[j] = j == RootJoint ? 0f : Mathf.Clamp01(1f - (miss - .10f) / .22f);
                }
                else
                {
                    miss = .5f;
                    obsGate[j] = 0f;
                }

                float lf = (float)Math.Clamp((double)Norm(dctPelvis[1, j]) * 12.0, 0.0, 3.0);
                Vector3 accel = bodyCarried[7, j] - 2f * bodyCarried[6, j] + bodyCarried[5, j];
                float hf = (float)Math.Clamp((double)Norm(accel) * 15.0, 0.0, 3.0);

                ctxBuf[0] = 1f;
                ctxBuf[1] = vis[7, j] ? 1f : 0f;
                ctxBuf[2] = vis[6, j] ? 1f : 0f;
                ctxBuf[3] = miss * 4f;
                ctxBuf[4] = cf;
                ctxBuf[5] = extRatio;
                ctxBuf[6] = radOut;
                ctxBuf[7] = lf;
                ctxBuf[8] = hf;
                ctxBuf[9] = depthFactor;
                ctxBuf[11] = cadence;
                ctxBuf[12] = GroupTrunk[j];
                ctxBuf[13] = GroupProx[j];
                ctxBuf[14] = GroupMid[j];
                ctxBuf[15] = GroupDist[j];
                Vector3 deltaV = Vector3.zero, localV = Vector3.zero;
                if (IsV2)
                    ComputeMotionContext(j, seconds, start, hasLongWindow, out deltaV, out localV);
                // Keep this joint's velocity available to descendants, but skip the dense
                // layers when the projected residual is guaranteed to be exactly zero.
                if (obsGate[j] == 0f) continue;

                for (int c = 0; c < 3; c++)
                {
                    ctxBuf[10] = c == 0 ? camX : (c == 1 ? 0f : camZ);
                    for (int k = 0; k < DctModes; k++)
                    {
                        motBuf[k] = GetAxis(dctPelvis[k, j], c) * 10f;
                        motBuf[4 + k] = GetAxis(dctLocal[k, j], c) * 10f;
                        motBuf[8 + k] = GetAxis(dctPelvis[k, ps], c) * 10f;
                    }
                    motBuf[12] = (GetAxis(bodyCarried[6, j], c) - GetAxis(anchor[j], c)) * 15f;
                    motBuf[13] = (GetAxis(bodyCarried[5, j], c) - GetAxis(anchor[j], c)) * 10f;
                    if (IsV2)
                    {
                        motBuf[14] = Mathf.Clamp(GetAxis(velocity[j], c), -5f, 5f);
                        motBuf[15] = Mathf.Clamp(GetAxis(deltaV, c), -5f, 5f);
                        motBuf[16] = Mathf.Clamp(GetAxis(localV, c), -5f, 5f);
                        motBuf[17] = Mathf.Clamp(GetAxis(velocity[ps], c), -5f, 5f);
                        for (int k = 0; k < DctModes; k++)
                            motBuf[18 + k] = hasLongWindow ? GetAxis(dctLong[k, j], c) * 5f : 0f;
                    }

                    for (int hIdx = 0; hIdx < channels; hIdx++)
                    {
                        double sumM = 0.0;
                        for (int i = 0; i < motionFeatures; i++) sumM += (double)motBuf[i] * wMot[i * channels + hIdx];
                        float hm = (float)Math.Tanh((float)sumM);

                        double sumC = bCtx[hIdx];
                        for (int i = 0; i < contextFeatures; i++) sumC += (double)ctxBuf[i] * wCtx[i * channels + hIdx];
                        float preC = .5f * (float)sumC;
                        float gc = 1f + (float)Math.Tanh(preC);
                        zBuf[hIdx] = hm * gc;
                    }
                    for (int hz = 0; hz < heads; hz++)
                    {
                        double sumO = 0.0;
                        for (int hIdx = 0; hIdx < channels; hIdx++) sumO += (double)zBuf[hIdx] * vOut[hIdx * heads + hz];
                        float delta = ResidualCap * (float)Math.Tanh((float)sumO / ResidualCap) * obsGate[j];
                        if (IsV2)
                        {
                            double logit = 0.0;
                            for (int i = 0; i < CtxDim; i++)
                                logit += (double)ctxBuf[i] * wConfidence[i * Horizons + hz];
                            delta *= (float)(1.0 / (1.0 + Math.Exp(-(float)logit)));
                        }
                        residual[hz, j, c] = delta;
                    }
                }
            }

            // 7. Hierarchical S^2 spherical manifold reconstruction & inverse SO(2) transform to camera mm.
            float noise = 0f, retreat = 0f;
            if (UsesStabilization)
            {
                ComputeStabilityGates(seconds, start, out noise, out retreat);
                FitMissingBoneTrends(seconds, start);
            }
            int outputOffset = future.Length / Joints - heads;
            for (int hz = Math.Max(0, -outputOffset); hz < heads; hz++)
            {
                pred[hz, RootJoint] = Vector3.zero;
                for (int idx = 1; idx < Joints; idx++)
                {
                    int j = RootFirst[idx];
                    int p = Parent[j];
                    Vector3 bAnc = anchor[j] - anchor[p];
                    Vector3 res = obsGate[j] > 0f
                        ? new Vector3(residual[hz, j, 0], residual[hz, j, 1], residual[hz, j, 2])
                        : Vector3.zero;
                    Vector3 bNew = bAnc + res;
                    if (UsesStabilization) bNew = StabilizeBone(j, p, bNew, noise, hz);
                    if (retreat > 0f && lastSeen[j] >= 0)
                    {
                        Vector3 hold = bodyCarried[lastSeen[j], j] - pred[hz, p];
                        bNew += (hold - bNew) * retreat;
                    }
                    float L = boneLen[j];
                    if (L > .015f && firstSeen[j] >= 0 && firstSeen[p] >= 0)
                    {
                        float norm = Norm(bNew);
                        if (norm > 1e-6f)
                        {
                            float targetLen = !vis[Frames - 1, j] ? L : Mathf.Clamp(norm, .95f * L, 1.05f * L);
                            bNew *= targetLen / norm;
                        }
                    }
                    pred[hz, j] = pred[hz, p] + bNew;
                }
                for (int j = 0; j < Joints; j++)
                    future[(hz + outputOffset) * Joints + j] = FromBody(pred[hz, j], ux, uz) * 1000f;
            }
            if (!IsV2 && outputOffset > 0)
            {
                for (int j = 0; j < Joints; j++)
                {
                    future[j] = anchorCameraMm[j];
                    future[Joints + j] = Vector3.Lerp(future[j], future[2 * Joints + j], .5f);
                }
            }
        }

        // Compare velocities only within observed triples. Fast coordinated movement
        // can also produce large changes, so release the hold as net speed rises.
        void ComputeStabilityGates(double[] seconds, int start, out float noise, out float retreat)
        {
            double change = 0, travel = 0, displacement = 0, elapsed = 0;
            int triples = 0;
            for (int j = 0; j < Joints; j++)
            {
                Vector3 net = Vector3.zero, previous = Vector3.zero;
                for (int t = 1; t < Frames; t++)
                {
                    if (!vis[t, j] || !vis[t - 1, j]) continue;
                    double dt = Math.Max(.01, seconds[start + t] - seconds[start + t - 1]);
                    Vector3 step = bodyCarried[t, j] - bodyCarried[t - 1, j];
                    net += step;
                    elapsed += dt;
                    Vector3 current = step / (float)dt;
                    if (t >= 2 && vis[t - 2, j])
                    {
                        change += Norm(current - previous);
                        travel += Norm(current) + Norm(previous);
                        triples++;
                    }
                    previous = current;
                }
                displacement += Norm(net);
            }
            float variation = (float)(change / Math.Max(.001, travel));
            float meanSpeed = (float)(travel / Math.Max(1, 2 * triples));
            float netSpeed = (float)(displacement / Math.Max(.001, elapsed));
            noise = Mathf.Clamp01((variation - .70f) / .10f);
            float reversal = variation / Mathf.Max(1f, meanSpeed);
            retreat = .65f * Mathf.Clamp01((reversal - .40f) / .10f)
                * Mathf.Clamp01((.75f - netSpeed) / .25f) * (1f - noise);
        }

        // Fit the local bone vector against packet time only when three or more
        // recent samples are missing. Never fit velocities to carried poses.
        void FitMissingBoneTrends(double[] seconds, int start)
        {
            Array.Clear(trendGain, 0, Joints);
            for (int j = 0; j < Joints; j++)
            {
                int p = Parent[j];
                if (p < 0 || lastSeen[j] < 2 || lastSeen[j] >= Frames - 3) continue;
                double end = seconds[start + Frames - 1];
                double sumT = 0, sumX = 0, sumY = 0, sumZ = 0, first = 0, last = 0;
                int count = 0;
                for (int t = 0; t < Frames; t++)
                {
                    if (!vis[t, j] || !vis[t, p]) continue;
                    last = seconds[start + t] - end;
                    if (count == 0) first = last;
                    Vector3 b = localBone[t, j];
                    sumT += last; sumX += b.x; sumY += b.y; sumZ += b.z;
                    count++;
                }
                if (count < 3) continue;
                double sxx = 0, syy = 0, sx = 0, sy = 0, sz = 0;
                for (int t = 0; t < Frames; t++)
                {
                    if (!vis[t, j] || !vis[t, p]) continue;
                    double dt = seconds[start + t] - end - sumT / count;
                    Vector3 b = localBone[t, j];
                    double x = b.x - sumX / count, y = b.y - sumY / count, z = b.z - sumZ / count;
                    sxx += dt * dt;
                    sx += dt * x; sy += dt * y; sz += dt * z;
                    syy += x * x + y * y + z * z;
                }
                if (sxx <= 1e-8) continue;
                Vector3 v = new Vector3((float)(sx / sxx), (float)(sy / sxx), (float)(sz / sxx));
                double speed = Norm(v);
                double quality = speed * speed * sxx / Math.Max(syy, 1e-8);
                double gain = Math.Clamp((quality - .50) / .35, 0, 1)
                    * Math.Clamp((speed * (last - first) - .012) / .030, 0, 1)
                    * Math.Clamp((.90 - speed) / .30, 0, 1);
                trend[j] = v;
                trendGain[j] = (float)gain;
                trendAge[j] = (float)-last;
            }
        }

        Vector3 StabilizeBone(int j, int p, Vector3 bone, float noise, int hz)
        {
            if (firstSeen[j] < 0)
            {
                int mirror = Mirror[j], mp = Parent[mirror];
                if (mirror == j || mp < 0 || firstSeen[mirror] < 0 || firstSeen[mp] < 0)
                    return bone;
                Vector3 reflected = anchor[mirror] - anchor[mp];
                reflected.x = -reflected.x;
                float norm = Norm(reflected);
                float length = boneLen[j];
                return norm > 1e-6f && length > .015f ? reflected * (length / norm) : bone;
            }
            if (trendGain[j] > 0f)
            {
                float lead = Mathf.Min(.10f, trendAge[j] + hz / 30f);
                Vector3 target = localBone[Frames - 1, j] + trend[j] * lead;
                return bone + (target - bone) * trendGain[j];
            }
            if (noise <= 0f) return bone;
            for (int t = 0; t < Frames; t++)
                if (!vis[t, j] || !vis[t, p]) return bone;
            float travel = Mathf.Max(Norm(dctPelvis[1, j]), Norm(dctLocal[1, j]));
            float weight = noise * Mathf.Clamp01(1.5f - travel / .05f);
            // The local DC coefficient is sqrt(8) times the mean anchor-relative bone.
            Vector3 mean = localBone[Frames - 1, j] + dctLocal[0, j] / Mathf.Sqrt(Frames);
            return bone + (mean - bone) * weight;
        }

        // The long branch uses the short branch's heading and anchor. Missing observations
        // contribute zero displacement, so an occlusion cannot create synthetic motion.
        void ComputeLongDct(SkeletonBody[] history, float ux, float uz)
        {
            Array.Clear(earlySeenCount, 0, Joints);
            for (int t = 0; t < LongFrames - Frames; t++)
            {
                var body = history[t];
                var root = body?.Joint(JointType.BaseSpine);
                bool rootOk = Visible(root);
                for (int j = 0; j < Joints; j++)
                {
                    var joint = body?.Joint((JointType)j);
                    if (rootOk && Visible(joint))
                    {
                        Vector3 point = (joint.position - root.position) * .001f;
                        longDelta[t, j] = ToBody(point, ux, uz) - anchor[j];
                        earlySeenCount[j]++;
                    }
                    else longDelta[t, j] = Vector3.zero;
                }
            }
            for (int t = 0; t < Frames; t++)
                for (int j = 0; j < Joints; j++)
                    longDelta[LongFrames - Frames + t, j] = vis[t, j] ? bodyCarried[t, j] - anchor[j] : Vector3.zero;
            for (int k = 0; k < DctModes; k++)
                for (int j = 0; j < Joints; j++)
                {
                    double x = 0.0, y = 0.0, z = 0.0;
                    for (int t = 0; t < LongFrames; t++)
                    {
                        double basis = LongDctBasis[k, t];
                        Vector3 d = longDelta[t, j];
                        x += basis * d.x; y += basis * d.y; z += basis * d.z;
                    }
                    dctLong[k, j] = new Vector3((float)x, (float)y, (float)z);
                }
        }

        // Differentiate actual observations, skipping any filled samples. An unseen interval
        // is distinct from a measured zero velocity, which should suppress extrapolation.
        void ComputeMotionContext(int j, double[] seconds, int start, bool hasLongWindow,
                                  out Vector3 deltaV, out Vector3 localV)
        {
            int count = 0, a = -1, b = -1, c = -1;
            for (int t = 0; t < Frames; t++)
            {
                if (!vis[t, j]) continue;
                a = b; b = c; c = t;
                count++;
            }
            float dt = 0f, reverse = 0f;
            Vector3 v = Vector3.zero;
            deltaV = localV = Vector3.zero;
            if (b >= 0)
            {
                dt = (float)Math.Max(.01, seconds[start + c] - seconds[start + b]);
                v = (bodyCarried[c, j] - bodyCarried[b, j]) / dt;
                localV = (localBone[c, j] - localBone[b, j]) / dt;
            }
            velocity[j] = v;
            float speed = Norm(v);
            if (a >= 0)
            {
                float prevDt = (float)Math.Max(.01, seconds[start + b] - seconds[start + a]);
                Vector3 prevV = (bodyCarried[b, j] - bodyCarried[a, j]) / prevDt;
                deltaV = v - prevV;
                float dot = (float)((double)v.x * prevV.x + (double)v.y * prevV.y + (double)v.z * prevV.z);
                reverse = Mathf.Max(0f, -dot / Mathf.Max(.01f, speed * Norm(prevV)));
            }
            if (b >= 0) obsGate[j] *= Mathf.Clamp01(speed - .35f);
            ctxBuf[16] = Mathf.Min(speed, 5f);
            ctxBuf[17] = Mathf.Min(Norm(deltaV), 5f);
            ctxBuf[18] = reverse;
            ctxBuf[19] = (float)count / Frames;
            ctxBuf[20] = Mathf.Min(dt * 10f, 2f);
            ctxBuf[21] = b >= 0 ? 1f : 0f;
            ctxBuf[22] = hasLongWindow ? 1f : 0f;
            ctxBuf[23] = hasLongWindow ? (float)earlySeenCount[j] / (LongFrames - Frames) : 0f;
        }

        static float GetAxis(Vector3 v, int c) => c == 0 ? v.x : (c == 1 ? v.y : v.z);

        static Vector3 ToBody(Vector3 v, float ux, float uz) =>
            new Vector3((float)((double)v.x * ux + (double)v.z * uz), v.y, (float)(-(double)v.x * uz + (double)v.z * ux));

        static Vector3 FromBody(Vector3 v, float ux, float uz) =>
            new Vector3((float)((double)v.x * ux - (double)v.z * uz), v.y, (float)((double)v.x * uz + (double)v.z * ux));

        static float Norm(Vector3 v) => (float)Math.Sqrt((double)v.x * v.x + (double)v.y * v.y + (double)v.z * v.z);

        static bool Visible(SkeletonJoint joint) => joint != null && joint.status == 2 &&
            float.IsFinite(joint.position.x) && float.IsFinite(joint.position.y) && float.IsFinite(joint.position.z);
    }
}
