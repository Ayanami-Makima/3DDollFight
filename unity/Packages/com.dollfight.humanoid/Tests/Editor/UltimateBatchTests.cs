using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DollFight.Tests
{
    public sealed class UltimateBatchTests
    {
        static readonly Type Batch = typeof(DuelArtDirection).Assembly.GetType("DollFight.DuelUltimateStage", true)
            .GetNestedType("Batch", BindingFlags.NonPublic);
        static readonly Type StreamType = Batch.GetField("stream", BindingFlags.NonPublic | BindingFlags.Instance).FieldType;
        static IDisposable CreateStream(bool buffered) =>
            buffered ? (IDisposable)Activator.CreateInstance(StreamType, 32) : null;
        static void Commit(IDisposable stream)
        {
            if (stream != null) StreamType.GetMethod("Commit").Invoke(stream, null);
        }

        static bool SupportsBuffers => SystemInfo.graphicsShaderLevel >= 45 && SystemInfo.supportsComputeShaders &&
            SystemInfo.maxComputeBufferInputsVertex > 0;

        [TestCase(true)]
        [TestCase(false)]
        public void BufferedShaderMatchesCpuGeometryOnTheSameTarget(bool ground)
        {
            if (!SupportsBuffers) Assert.Ignore("Requires vertex structured buffers.");
            const int size = 96;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(size, size, 24);
            var pixels = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] Render(bool buffered)
            {
                var host = new GameObject("Ultimate comparison");
                var shader = Resources.Load<Shader>("DollFight/Shaders/Ultimate" + (ground ? "Ground" : "Atmosphere"));
                var material = new Material(shader);
                using var stream = CreateStream(buffered);
                var batch = (IDisposable)Activator.CreateInstance(Batch, host.transform, "Test", material,
                    32, 64, ground, stream);
                try
                {
                    void Call(string name, params object[] args) => Batch.GetMethod(name).Invoke(batch, args);
                    Call("Begin");
                    Call("Quad", new Vector3(-.8f, -.8f), new Vector3(.6f, -.8f),
                        new Vector3(.6f, .8f), new Vector3(-.8f, .8f), Color.cyan, 2f);
                    if (ground)
                        Call("Triangle", Vector3.down, new Vector3(.85f, 0), Vector3.up, Color.yellow);
                    else
                        Call("SoftPuff", Vector3.right * .27f, Vector3.right * .65f, Vector3.up * .7f, Color.yellow);
                    if (buffered)
                    {
                        // Force multiple page transitions without waiting for a frame. Each shape
                        // must use the new offset after another batch occupies the start of a range.
                        var prefix = Array.CreateInstance(StreamType.GetGenericArguments()[0], 28);
                        for (int pass = 0; pass < 15; ++pass)
                        {
                            StreamType.GetMethod("Append").Invoke(stream, new object[] { prefix, 20 + pass % 9 });
                            Call("Upload");
                            Commit(stream);
                        }
                    }
                    else Call("Upload");
                    Assert.That(material.IsKeywordEnabled("DOLLFIGHT_ULTIMATE_FACES"), Is.EqualTo(buffered));
                    using var commands = new CommandBuffer();
                    commands.SetRenderTarget(target);
                    commands.ClearRenderTarget(true, true, Color.black);
                    commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(-1, 1, -1, 1, -2, 2));
                    commands.DrawMesh(host.GetComponentInChildren<MeshFilter>().sharedMesh, Matrix4x4.identity, material);
                    Graphics.ExecuteCommandBuffer(commands);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    return pixels.GetPixels32();
                }
                finally
                {
                    batch.Dispose();
                    Object.DestroyImmediate(host);
                    Object.DestroyImmediate(material);
                }
            }

            try
            {
                var reference = Render(false);
                var actual = Render(true);
                int visible = 0, different = 0;
                for (int i = 0; i < actual.Length; i++)
                {
                    if (reference[i].g > 10) visible++;
                    if (Math.Abs(actual[i].r - reference[i].r) > 2 || Math.Abs(actual[i].g - reference[i].g) > 2 ||
                        Math.Abs(actual[i].b - reference[i].b) > 2) different++;
                }
                Assert.That(visible, Is.GreaterThan(100), "Expected non-empty, non-error shader output.");
                Assert.That(different, Is.LessThan(10), "Only edge rasterization differences are expected.");
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        [TestCase(false, true)]
        public void MixedEffectsPreserveOrderAndCapacityWhenCountsChange(bool ground, bool buffered)
        {
            if (buffered && !SupportsBuffers) Assert.Ignore("Vertex buffers unavailable on this device.");
            var host = new GameObject("Ultimate batch check");
            var material = new Material(Resources.Load<Shader>("DollFight/Shaders/Ultimate" + (ground ? "Ground" : "Atmosphere")));
            int size = ground ? 3 : 10;
            int elements = ground ? 3 : 27;
            int stride = ground ? 4 : 10;
            using var stream = CreateStream(buffered);
            var batch = (IDisposable)Activator.CreateInstance(Batch, host.transform, "Test batch", material,
                4 + size, 6 + elements, ground, stream);
            try
            {
                var mesh = host.GetComponentInChildren<MeshFilter>().sharedMesh;
                void Call(string method, params object[] args)
                {
                    Batch.GetMethod(method).Invoke(batch, args);
                    if (method == "Upload") Commit(stream);
                }
                void Quad() => Call("Quad", Vector3.zero, Vector3.right, Vector3.one, Vector3.up, Color.blue, 2f);
                void Detail() => Call(ground ? "Triangle" : "SoftPuff", Vector3.zero, Vector3.right, Vector3.up, Color.red);

                // A quad, then a triangle or a closed nine-sided fan, then an excess quad.
                Call("Begin"); Quad(); Detail(); Quad(); Call("Upload");
                Assert.That(material.IsKeywordEnabled("DOLLFIGHT_ULTIMATE_FACES"), Is.EqualTo(buffered));
                Assert.That(mesh.indexFormat, Is.EqualTo(IndexFormat.UInt16));
                int first = buffered ? stride : 4;
                var indices = mesh.GetIndices(0);
                Assert.That(indices.Length, Is.EqualTo(6 + elements));
                Assert.That(indices[6], Is.EqualTo(first));
                Assert.That(indices[indices.Length - 1], Is.EqualTo(first + (ground ? 2 : 1)));

                // Change the topology without changing either count, then shrink, clear and regrow it.
                Call("Begin"); Detail(); Quad(); Call("Upload");
                var reversed = mesh.GetIndices(0);
                Assert.That(reversed[elements], Is.EqualTo(buffered ? stride : size));
                Assert.That(reversed[elements + 5], Is.EqualTo((buffered ? stride : size) + 3));
                Call("Begin"); Detail(); Call("Upload");
                Assert.That(mesh.GetIndexCount(0), Is.EqualTo(elements));
                Call("Begin"); Call("Upload");
                Assert.That(mesh.GetIndexCount(0), Is.Zero);
                Call("Begin"); Detail(); Quad(); Call("Upload");
                Assert.That(mesh.GetIndices(0), Is.EqualTo(reversed));
                Call("Begin"); Quad(); Detail(); Call("Upload");
                Assert.That(mesh.GetIndices(0), Is.EqualTo(indices));
            }
            finally
            {
                batch.Dispose();
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(material);
            }
        }
    }
}
