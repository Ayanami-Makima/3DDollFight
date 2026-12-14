using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace DollFight
{
    // All batches share one upload. Each one keeps its own material and draw order.
    sealed class EffectUpload<T> : IDisposable where T : unmanaged
    {
        const int CapacityMultiplier = 4;
        readonly T[] staging;
        readonly GraphicsBuffer ordered;
        readonly GraphicsBuffer[] pages = new GraphicsBuffer[2];
        GraphicsFence retired;
        bool hasRetiredPage;
        int page, written, offset, count;
        public GraphicsBuffer Buffer { get; private set; }

        public EffectUpload(int capacity)
        {
            staging = new T[capacity];
            int stride = Marshal.SizeOf<T>();
            ordered = Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, stride);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12 || !SystemInfo.supportsGraphicsFence) return;
            try
            {
                for (int i = 0; i < pages.Length; ++i)
                    pages[i] = new GraphicsBuffer(GraphicsBuffer.Target.Structured,
                        GraphicsBuffer.UsageFlags.LockBufferForWrite, capacity * CapacityMultiplier, stride);
            }
            catch { Dispose(); throw; }
        }

        void BeginUpload()
        {
            if (pages[0] == null) return;
            // Each submission writes a fresh range. Fence the entire page after its
            // last draw. A busy page uses an ordered copy instead of stalling the CPU.
            if (written + staging.Length > pages[page].count)
            {
                if (hasRetiredPage && !retired.passed)
                {
                    Buffer = ordered;
                    offset = 0;
                    return;
                }
                retired = Graphics.CreateGraphicsFence(GraphicsFenceType.CPUSynchronisation,
                    SynchronisationStageFlags.AllGPUOperations);
                hasRetiredPage = true;
                page = 1 - page;
                written = 0;
            }
            Buffer = pages[page];
            offset = written;
        }

        public int Append(T[] source, int length)
        {
            if (count == 0) BeginUpload();
            int start = count;
            Array.Copy(source, 0, staging, start, length);
            count += length;
            return offset + start;
        }

        public void Commit()
        {
            if (count == 0) return;
            if (Buffer == ordered) ordered.SetData(staging, 0, 0, count);
            else
            {
                var destination = Buffer.LockBufferForWrite<T>(offset, count);
                try { NativeArray<T>.Copy(staging, 0, destination, 0, count); }
                finally { Buffer.UnlockBufferAfterWrite<T>(count); }
                written += count;
            }
            count = 0;
        }

        public void Dispose()
        {
            ordered.Dispose();
            foreach (var buffer in pages) buffer?.Dispose();
        }
    }
}
