using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    /// <summary>A fake process image: one memory region we can poke structures into.</summary>
    class FakeMemory : IProcessMemory
    {
        readonly long baseAddr;
        readonly byte[] data;
        readonly bool writable;

        public FakeMemory(long baseAddr, int size, bool writable = true)
        {
            this.baseAddr = baseAddr;
            this.data = new byte[size];
            this.writable = writable;
        }

        public int Pid { get { return 1; } }
        public bool IsAlive { get { return true; } }
        public void Dispose() { }

        public IEnumerable<MemRegion> Regions()
        {
            yield return new MemRegion { Base = baseAddr, Size = data.Length, Writable = writable };
        }

        public int Read(long address, byte[] buffer, int count)
        {
            long off = address - baseAddr;
            if (off < 0 || off >= data.Length) return 0;
            int n = (int)Math.Min(count, data.Length - off);
            Buffer.BlockCopy(data, (int)off, buffer, 0, n);
            return n;
        }

        public void PutLong(long addr, long v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, data, (int)(addr - baseAddr), 8); }
        public void PutInt(long addr, int v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, data, (int)(addr - baseAddr), 4); }
        public void PutFloat(long addr, float v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, data, (int)(addr - baseAddr), 4); }
        public void PutAscii(long addr, string s) { byte[] b = Encoding.ASCII.GetBytes(s); Buffer.BlockCopy(b, 0, data, (int)(addr - baseAddr), b.Length); }
    }

    public class IgtDiscoveryTests
    {
        const long Base = 0x100000;

        // ---- FindBytes / FindWords

        [Test]
        public void FindBytes_Sees_A_Match_Across_A_Chunk_Boundary_Exactly_Once()
        {
            int size = IgtDiscovery.ChunkSize + 4096;
            var m = new FakeMemory(Base, size);
            long straddle = Base + IgtDiscovery.ChunkSize - 3;     // starts 3 bytes before the boundary
            m.PutAscii(straddle, "Needle\0");
            m.PutAscii(Base + 100, "Needle\0");

            var hits = IgtDiscovery.FindBytes(m, Encoding.ASCII.GetBytes("Needle\0"), null);

            CollectionAssert.AreEquivalent(new[] { Base + 100, straddle }, hits);
        }

        [Test]
        public void FindWords_Returns_Aligned_Addresses_Of_Matching_Values()
        {
            var m = new FakeMemory(Base, 0x1000);
            m.PutLong(Base + 0x10, 0x123456789L);
            m.PutLong(Base + 0x200, 0x123456789L);
            m.PutLong(Base + 0x300, 0x42L);

            var hits = IgtDiscovery.FindWords(m, new HashSet<long> { 0x123456789L }, false, null);

            CollectionAssert.AreEquivalent(new[] { Base + 0x10, Base + 0x200 }, hits);
        }

        [Test]
        public void FindWords_Can_Be_Limited_To_Writable_Memory()
        {
            var m = new FakeMemory(Base, 0x1000, false);
            m.PutLong(Base + 0x10, 0x123456789L);
            var targets = new HashSet<long> { 0x123456789L };

            Assert.AreEqual(0, IgtDiscovery.FindWords(m, targets, true, null).Count);
            Assert.AreEqual(1, IgtDiscovery.FindWords(m, targets, false, null).Count);
        }

        [Test]
        public void SaneTimer_Accepts_Zero_And_Rejects_Garbage()
        {
            Assert.IsTrue(IgtDiscovery.SaneTimer(0f));
            Assert.IsTrue(IgtDiscovery.SaneTimer(1234.5f));
            Assert.IsFalse(IgtDiscovery.SaneTimer(float.NaN));
            Assert.IsFalse(IgtDiscovery.SaneTimer(-1f));
            Assert.IsFalse(IgtDiscovery.SaneTimer(float.PositiveInfinity));
            Assert.IsFalse(IgtDiscovery.SaneTimer(1e12f));
        }
    }
}
