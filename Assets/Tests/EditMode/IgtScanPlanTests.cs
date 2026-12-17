using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class IgtScanPlanTests
    {
        class FakeRegions : IProcessMemory
        {
            public readonly List<MemRegion> List = new List<MemRegion>();
            public int Pid { get { return 1; } }
            public bool IsAlive { get { return true; } }
            public void Dispose() { }
            public IEnumerable<MemRegion> Regions() { return List; }
            public int Read(long address, byte[] buffer, int count) { return 0; }
            public FakeRegions Add(long size, bool writable)
            {
                List.Add(new MemRegion { Base = 0x1000 * (List.Count + 1), Size = size, Writable = writable });
                return this;
            }
        }

        static readonly DateTime T0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        static readonly RegionSignature Layout = new RegionSignature { Count = 40, WritableBytes = 1000 };

        [Test]
        public void The_Safety_Net_Backs_Off_From_15_To_30_To_60_Seconds()
        {
            Assert.AreEqual(15, IgtScanPlan.SafetyNetSeconds(0));
            Assert.AreEqual(30, IgtScanPlan.SafetyNetSeconds(1));
            Assert.AreEqual(60, IgtScanPlan.SafetyNetSeconds(2));
            Assert.AreEqual(60, IgtScanPlan.SafetyNetSeconds(50));
        }

        [Test]
        public void The_Signature_Is_The_Region_Count_And_The_Writable_Bytes()
        {
            var sig = IgtScanPlan.Signature(new FakeRegions().Add(100, true).Add(5000, false).Add(40, true));
            Assert.AreEqual(3, sig.Count);
            Assert.AreEqual(140, sig.WritableBytes);
        }

        [Test]
        public void Nothing_Is_Put_Off_Before_A_Pass_Has_Found_Nothing()
        {
            DateTime until;
            Assert.IsFalse(new IgtScanPlan().CanDefer(Layout, T0, out until));
        }

        [Test]
        public void The_Same_Layout_Waits_Until_15_Seconds_After_The_Empty_Pass()
        {
            var plan = new IgtScanPlan();
            plan.RecordEmpty(Layout, T0);
            DateTime until;
            Assert.IsTrue(plan.CanDefer(Layout, T0.AddSeconds(4), out until));
            Assert.AreEqual(T0.AddSeconds(15), until);
            Assert.IsTrue(plan.CanDefer(Layout, T0.AddSeconds(14.9), out until));
        }

        [Test]
        public void The_Same_Layout_Is_Never_Put_Off_Past_15_Seconds()
        {
            var plan = new IgtScanPlan();
            plan.RecordEmpty(Layout, T0);
            DateTime until;
            Assert.IsFalse(plan.CanDefer(Layout, T0.AddSeconds(15), out until));
            Assert.IsFalse(plan.CanDefer(Layout, T0.AddSeconds(60), out until));
        }

        [Test]
        public void A_Changed_Layout_Scans_At_Once()
        {
            var plan = new IgtScanPlan();
            plan.RecordEmpty(Layout, T0);
            DateTime until;
            Assert.IsFalse(plan.CanDefer(new RegionSignature { Count = 41, WritableBytes = 1000 }, T0.AddSeconds(4), out until));
            Assert.IsFalse(plan.CanDefer(new RegionSignature { Count = 40, WritableBytes = 1001 }, T0.AddSeconds(4), out until));
        }

        [Test]
        public void Reset_Forgets_The_Empty_Pass()
        {
            var plan = new IgtScanPlan();
            plan.RecordEmpty(Layout, T0);
            plan.Reset();
            DateTime until;
            Assert.IsFalse(plan.CanDefer(Layout, T0.AddSeconds(4), out until));
        }

        [Test]
        public void A_New_Empty_Pass_Restarts_The_15_Second_Cap()
        {
            var plan = new IgtScanPlan();
            plan.RecordEmpty(Layout, T0);
            plan.RecordEmpty(Layout, T0.AddSeconds(15));
            DateTime until;
            Assert.IsTrue(plan.CanDefer(Layout, T0.AddSeconds(20), out until));
            Assert.AreEqual(T0.AddSeconds(30), until);
        }
    }
}
