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
        const long NameStr = Base + 0x100;   // "StatsLogger\0"
        const long Klass = Base + 0x200;     // MonoClass
        const long VTable = Base + 0x400;    // MonoVTable
        const long Statics = Base + 0x600;   // static data block
        const long Instance = Base + 0x800;  // the StatsLogger object

        // class struct -> vtable -> static block -> instance, laid out the way Mono links them
        static FakeMemory BuildProcess(int nameOffset, bool withStaticChain, float timer = 12.5f, bool writable = true)
        {
            var m = new FakeMemory(Base, 0x2000, writable);
            m.PutAscii(NameStr, "StatsLogger\0");
            m.PutLong(Klass + nameOffset, NameStr);            // MonoClass.name
            m.PutLong(Klass, Klass);                           // element_class points at itself
            m.PutLong(VTable, Klass);                          // MonoVTable.klass
            m.PutLong(VTable + 0x10, 0x7FF000000000L);         // MonoVTable.domain
            if (withStaticChain) m.PutLong(VTable + 0x60, Statics);   // slot after the method table
            m.PutLong(Statics, Instance);                      // first static field = active instance
            m.PutLong(Instance, VTable);                       // object header
            m.PutFloat(Instance + 0xB0, timer);                // _recordTimer
            return m;
        }

        [Test]
        public void Finds_Class_VTable_Instance_And_Static_Chain()
        {
            var res = IgtDiscovery.Discover(BuildProcess(0x48, true), new IgtOptions(), null, null);

            Assert.IsTrue(res.ClassFound);
            CollectionAssert.Contains(res.VTables, VTable);
            CollectionAssert.Contains(res.Instances, Instance);
            Assert.AreEqual(Statics, res.ChainPointer);
            Assert.AreEqual(VTable + 0x60, res.ChainSlot);
        }

        [TestCase(0x38)]
        [TestCase(0x40)]
        [TestCase(0x48)]
        [TestCase(0x50)]
        [TestCase(0x58)]
        public void Works_For_Each_Name_Offset(int nameOffset)
        {
            var res = IgtDiscovery.Discover(BuildProcess(nameOffset, true), new IgtOptions(), null, null);
            Assert.AreEqual(Statics, res.ChainPointer);
        }

        [Test]
        public void Without_Static_Chain_It_Still_Reports_The_Instance()
        {
            var res = IgtDiscovery.Discover(BuildProcess(0x48, false), new IgtOptions(), null, null);

            Assert.AreEqual(0, res.ChainPointer);
            CollectionAssert.Contains(res.Instances, Instance);
        }

        [Test]
        public void Rejects_Instances_Without_A_Plausible_Timer()
        {
            var res = IgtDiscovery.Discover(BuildProcess(0x48, true, float.NaN), new IgtOptions(), null, null);
            CollectionAssert.DoesNotContain(res.Instances, Instance);
        }

        [Test]
        public void Rejects_Objects_That_Are_Not_Shaped_Like_StatsLogger()
        {
            var bad = BuildProcess(0x48, true);
            bad.PutLong(Instance + 0xB8, 0x123457L);          // "reference" field that is not an aligned pointer
            var res = IgtDiscovery.Discover(bad, new IgtOptions(), null, null);
            CollectionAssert.DoesNotContain(res.Instances, Instance);
            Assert.AreEqual(0, res.ChainPointer);

            var badRoom = BuildProcess(0x48, true);
            badRoom.PutLong(Instance + 0x70, 0x7FFFFFFF);       // room id far out of range
            Assert.IsFalse(IgtDiscovery.PlausibleInstance(badRoom, new IgtOptions(), Instance));
        }

        [Test]
        public void VTable_Created_When_The_Run_Starts_Is_Found_By_Refresh()
        {
            // main menu: the class metadata exists, but Mono has not created StatsLogger's vtable yet
            var m = new FakeMemory(Base, 0x2000);
            m.PutAscii(NameStr, "StatsLogger\0");
            m.PutLong(Klass + 0x48, NameStr);
            m.PutLong(Klass, Klass);

            var res = IgtDiscovery.Discover(m, new IgtOptions(), null, null);
            Assert.IsTrue(res.ClassFound);
            Assert.AreEqual(0, res.VTables.Count);
            Assert.IsTrue(res.ClassStructs.Contains(Klass));

            // the run starts: vtable, object and static link appear
            m.PutLong(VTable, Klass);
            m.PutLong(VTable + 0x10, 0x7FF000000000L);
            m.PutLong(VTable + 0x60, Statics);
            m.PutLong(Statics, Instance);
            m.PutLong(Instance, VTable);
            m.PutFloat(Instance + 0xB0, 3.5f);

            Assert.AreEqual(1, IgtDiscovery.RefreshVTables(m, res, null, null));
            IgtDiscovery.FindInstances(m, new IgtOptions(), res, null, null);
            Assert.AreEqual(Statics, res.ChainPointer);
            CollectionAssert.Contains(res.Instances, Instance);

            Assert.AreEqual(0, IgtDiscovery.RefreshVTables(m, res, null, null));   // nothing new the second time
        }

        [Test]
        public void Class_Struct_Created_When_The_Run_Starts_Is_Found_By_Refresh()
        {
            // main menu: only the class name in metadata exists, no MonoClass points at it yet
            var m = new FakeMemory(Base, 0x2000);
            m.PutAscii(NameStr, "StatsLogger\0");
            var res = IgtDiscovery.Discover(m, new IgtOptions(), null, null);
            Assert.IsTrue(res.ClassFound);
            Assert.AreEqual(0, res.ClassStructs.Count);
            Assert.AreEqual(0, IgtDiscovery.RefreshVTables(m, res, null, null));   // still nothing

            // the run starts: Mono creates the class, its vtable, the object and the static link
            m.PutLong(Klass + 0x48, NameStr);
            m.PutLong(Klass, Klass);
            m.PutLong(VTable, Klass);
            m.PutLong(VTable + 0x10, 0x7FF000000000L);
            m.PutLong(VTable + 0x60, Statics);
            m.PutLong(Statics, Instance);
            m.PutLong(Instance, VTable);
            m.PutFloat(Instance + 0xB0, 1.25f);

            Assert.AreEqual(1, IgtDiscovery.RefreshVTables(m, res, null, null));
            Assert.IsTrue(res.ClassStructs.Contains(Klass));
            IgtDiscovery.FindInstances(m, new IgtOptions(), res, null, null);
            Assert.AreEqual(Statics, res.ChainPointer);
        }

        [Test]
        public void Missing_Class_Is_Reported()
        {
            var res = IgtDiscovery.Discover(new FakeMemory(Base, 0x2000), new IgtOptions(), null, null);

            Assert.IsFalse(res.ClassFound);
            Assert.AreEqual(0, res.VTables.Count);
        }

        [Test]
        public void Class_Struct_Self_Pointers_Are_Not_Mistaken_For_VTables()
        {
            var m = new FakeMemory(Base, 0x2000);
            m.PutAscii(NameStr, "StatsLogger\0");
            m.PutLong(Klass + 0x48, NameStr);
            m.PutLong(Klass, Klass);          // element_class
            m.PutLong(Klass + 8, Klass);      // cast_class
            m.PutLong(Klass + 0x10, 0x7FF000000000L);

            var res = IgtDiscovery.Discover(m, new IgtOptions(), null, null);
            Assert.AreEqual(0, res.VTables.Count);
        }

        [Test]
        public void Only_Writable_Memory_Is_Searched_For_Pointers()
        {
            // same layout, but the whole region is read-only: the class name string is still found,
            // while the pointer scans (which only look at writable memory) find nothing
            var res = IgtDiscovery.Discover(BuildProcess(0x48, true, 12.5f, false), new IgtOptions(), null, null);

            Assert.IsTrue(res.ClassFound);
            Assert.AreEqual(0, res.VTables.Count);
        }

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
