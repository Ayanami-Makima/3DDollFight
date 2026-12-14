using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DollFight
{
    public sealed partial class AnimeParticleLayer
    {
        // The CPU owns lifetime, admission and alpha-blend order. The GPU owns motion.
        // A source is either a previous dense index, or the complement of a spawn index.
        sealed class GpuSimulation : IDisposable
        {
            [StructLayout(LayoutKind.Sequential)]
            struct State
            {
                public DrawParticle draw;
                public Vector4 velocityGravity, dynamics;
            }

            const string Kernel = "AdvanceParticles";
            static readonly int Previous = Shader.PropertyToID("_Previous");
            static readonly int Next = Shader.PropertyToID("_Next");
            static readonly int Spawns = Shader.PropertyToID("_Spawns");
            static readonly int Sources = Shader.PropertyToID("_Sources");
            static readonly int Output = Shader.PropertyToID("_Output");
            static readonly int Counts = Shader.PropertyToID("_Counts");
            static readonly int WindStep = Shader.PropertyToID("_WindStep");

            readonly ComputeShader shader;
            readonly int kernel;
            readonly GraphicsBuffer output;
            GraphicsBuffer previous, next, spawns, sources;
            readonly State[] births;
            readonly int[] order;
            // Only age and lifetime stay on the CPU. Do not copy the full particle on expiry.
            readonly (float age, float life)[] lifetimes;
            int advanceCount, spawnCount;
            Vector4 windStep;
            float clock;
            bool reordered, stepPending;

            public static GpuSimulation TryCreate(int capacity, GraphicsBuffer output)
            {
                var shader = Resources.Load<ComputeShader>("DollFight/Shaders/AnimeParticleSimulation");
                if (shader == null || !shader.HasKernel(Kernel)) return null;
                int kernel = shader.FindKernel(Kernel);
                if (!shader.IsSupported(kernel)) return null;
                try { return new GpuSimulation(shader, kernel, capacity, output); }
                catch (Exception e)
                {
                    Debug.LogWarning("Particle simulation falling back to CPU: " + e.Message);
                    return null;
                }
            }

            GpuSimulation(ComputeShader shader, int kernel, int capacity, GraphicsBuffer output)
            {
                this.shader = shader;
                this.kernel = kernel;
                this.output = output;
                births = new State[capacity];
                order = new int[capacity];
                lifetimes = new (float, float)[capacity];
                int stride = Marshal.SizeOf<State>();
                try
                {
                    previous = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, stride);
                    next = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, stride);
                    spawns = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, stride);
                    sources = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, sizeof(int));
                }
                catch { Dispose(); throw; }
            }

            public void Spawn(int index, in AnimeParticle p, float age, float seed)
            {
                // A full set of births can expire before Upload. Commit before reusing storage.
                if (spawnCount == births.Length) Flush(index);
                lifetimes[index] = (age, p.life);
                order[index] = ~spawnCount;
                births[spawnCount++] = new State {
                    draw = Pack(in p, age, seed),
                    velocityGravity = new Vector4(p.velocity.x, p.velocity.y, p.velocity.z, p.gravity),
                    dynamics = new Vector4(p.drag, p.spin, p.turbulence, p.bounce)
                };
            }

            public int Schedule(int count, float dt, Vector3 wind, float time)
            {
                if (stepPending) Flush(count);
                for (int i = 0; i < count; ++i)
                {
                    lifetimes[i].age += dt;
                    if (lifetimes[i].age >= lifetimes[i].life)
                    {
                        --count;
                        if (i == count) break;
                        lifetimes[i] = lifetimes[count];
                        order[i] = order[count];
                        reordered = true;
                        --i;
                    }
                }

                // Swing trails emitted after Simulate must still draw at age zero.
                advanceCount = count;
                windStep = new Vector4(wind.x, wind.y, wind.z, dt);
                clock = time;
                stepPending = true;
                return count;
            }

            public void Flush(int count)
            {
                if (count == 0) { Clear(); return; }
                if (!stepPending && spawnCount == 0) return;
                bool remap = reordered || spawnCount != 0;
                // Multiple dispatches can consume different births within one frame. SetData
                // keeps these uploads ordered even when the GPU hasn't read the last one yet.
                if (spawnCount != 0) spawns.SetData(births, 0, 0, spawnCount);
                if (remap) sources.SetData(order, 0, 0, count);
                // Resources.Load returns a shared shader. Bind every layer before its dispatch.
                shader.SetBuffer(kernel, Previous, previous);
                shader.SetBuffer(kernel, Next, next);
                shader.SetBuffer(kernel, Spawns, spawns);
                shader.SetBuffer(kernel, Sources, sources);
                shader.SetBuffer(kernel, Output, output);
                shader.SetVector(Counts, new Vector4(count, advanceCount, remap ? 1 : 0, clock));
                shader.SetVector(WindStep, windStep);
                shader.Dispatch(kernel, (count + 63) / 64, 1, 1);
                (previous, next) = (next, previous);
                if (remap) for (int i = 0; i < count; ++i) order[i] = i;
                Clear();
            }

            public void Clear()
            {
                spawnCount = advanceCount = 0;
                stepPending = reordered = false;
            }

            public void Dispose()
            {
                previous?.Dispose();
                next?.Dispose();
                spawns?.Dispose();
                sources?.Dispose();
            }
        }
    }
}
