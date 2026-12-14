using System.Reflection;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace DollFight.Tests
{
    public sealed class ParticleSimulationTests
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Snapshot
        {
            public Vector4 position, direction, color, start, life, timing;
        }

        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly MethodInfo Advance = typeof(AnimeParticleLayer).GetMethod("Advance", Private);
        static readonly FieldInfo Buffer = typeof(AnimeParticleLayer).GetField("particleBuffer", Private);

        static Snapshot[] Read(AnimeParticleLayer layer)
        {
            // Synchronous readback is deliberately limited to this small EditMode comparison.
            var records = new Snapshot[layer.Count];
            if (layer.Count != 0) ((GraphicsBuffer)Buffer.GetValue(layer)).GetData(records, 0, 0, records.Length);
            return records;
        }

        static AnimeParticle Particle(int id, float life)
        {
            return new AnimeParticle {
                shape = (AnimeParticleShape)(id % 10), life = life, age = .002f * (id % 4),
                position = new Vector3(id, .035f, -.7f), velocity = new Vector3(.16f, -3.6f, -.4f),
                gravity = 4, turbulence = .85f, bounce = .63f, spin = .8f, drag = 1.2f,
                size = .05f, endSize = -1, fadeIn = .01f, color = new Color(2, 3, .2f, .7f),
                ribbonStart = Vector3.up, ribbonStartTangent = Vector3.right, ribbonSampleTime = .011f
            };
        }

        static void Compare(AnimeParticleLayer reference, AnimeParticleLayer gpu)
        {
            reference.Upload();
            gpu.Upload();
            Assert.That(gpu.Count, Is.EqualTo(reference.Count));
            var a = Read(reference);
            var b = Read(gpu);
            for (int i = 0; i < a.Length; i++)
            {
                Assert.That(Vector4.Distance(a[i].position, b[i].position), Is.LessThan(.00005f), $"position/age {i}");
                Assert.That(Vector4.Distance(a[i].direction, b[i].direction), Is.LessThan(.00005f), $"direction/rotation {i}");
                Assert.That(b[i].start, Is.EqualTo(a[i].start));
                Assert.That(b[i].color, Is.EqualTo(a[i].color));
                Assert.That(b[i].life, Is.EqualTo(a[i].life));
                Assert.That(b[i].timing, Is.EqualTo(a[i].timing));
            }
        }

        [Test]
        public void ComputeMatchesCpuAcrossSwapsPostStepRibbonsAndRepeatedUploads()
        {
            if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsShaderLevel < 45 ||
                SystemInfo.maxComputeBufferInputsVertex < 1 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Compute and vertex structured buffers are required.");
            var shader = Resources.Load<Shader>("DollFight/Shaders/AnimeParticle");
            using var cpu = new AnimeParticleLayer("CPU reference", null, shader, 65, 0, false, gpuSimulation: false);
            using var gpu = new AnimeParticleLayer("GPU comparison", null, shader, 65, 0, false);
            Assert.IsTrue(gpu.UsesGpuSimulation);
            Assert.IsFalse(cpu.UsesGpuSimulation);
            void Emit(int id, float life)
            {
                var particle = Particle(id, life);
                Assert.That(gpu.Emit(in particle), Is.EqualTo(cpu.Emit(in particle)));
            }
            void Tick(float time)
            {
                object[] args = { .016f, new Vector3(.2f, .05f, -.8f), time };
                Advance.Invoke(cpu, args);
                Advance.Invoke(gpu, args);
            }

            // A full buffer including a partial final thread group. Validate capacity rejection.
            for (int i = 0; i <= 65; i++) Emit(i, i % 7 == 0 ? .01f : .18f + i * .001f);
            Tick(12);
            Emit(108, .25f);
            Compare(cpu, gpu);
            Compare(cpu, gpu);
            for (int i = 1; i <= 25; i++)
            {
                if (i % 3 == 0) Emit(i + 80, .06f);
                Tick(12 + .016f * i);
                if (i % 4 == 0) Emit(108, .07f);
                if (i != 6) Compare(cpu, gpu);
            }
            Tick(13);
            cpu.Clear(); gpu.Clear();
            Compare(cpu, gpu);
            Emit(8, .24f);
            Compare(cpu, gpu);
            Tick(14);
            Compare(cpu, gpu);

            // Clear uncommitted births, then keep 65 particles alive across two work groups.
            Emit(22, .15f);
            cpu.Clear(); gpu.Clear();
            for (int i = 0; i < 65; ++i) Emit(i, .5f);
            Compare(cpu, gpu);
            Tick(15);
            Compare(cpu, gpu);

            // Exhaust pending spawn storage, expire it all and immediately refill without Upload.
            cpu.Clear(); gpu.Clear();
            for (int i = 0; i < 65; ++i) Emit(i, .01f);
            Tick(16);
            for (int i = 0; i < 65; ++i) Emit(80 + i, .5f);
            Compare(cpu, gpu);
            Tick(16.016f);
            Compare(cpu, gpu);
        }
    }
}
