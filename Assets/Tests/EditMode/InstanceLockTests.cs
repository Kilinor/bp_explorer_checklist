using System;
using System.IO;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    /// <summary>One tracker per data folder (#149).</summary>
    public class InstanceLockTests
    {
        string dir;

        [SetUp]
        public void SetUp() { dir = Path.Combine(Path.GetTempPath(), "bp_lock_" + Guid.NewGuid().ToString("N")); }

        [TearDown]
        public void TearDown() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        [Test]
        public void The_First_Instance_Gets_The_Lock_And_Creates_The_Folder()
        {
            InstanceLock held;
            Assert.AreEqual(LockResult.Acquired, InstanceLock.TryAcquire(dir, out held));
            Assert.IsNotNull(held);
            Assert.IsTrue(File.Exists(Path.Combine(dir, InstanceLock.FileName)));
            held.Dispose();
        }

        [Test]
        public void A_Second_Instance_On_The_Same_Folder_Is_Refused()
        {
            InstanceLock first, second;
            Assert.AreEqual(LockResult.Acquired, InstanceLock.TryAcquire(dir, out first));
            Assert.AreEqual(LockResult.AlreadyRunning, InstanceLock.TryAcquire(dir, out second));
            Assert.IsNull(second);
            first.Dispose();
        }

        [Test]
        public void The_Lock_Can_Be_Taken_Again_Once_The_First_Instance_Has_Gone()
        {
            InstanceLock first, second;
            InstanceLock.TryAcquire(dir, out first);
            first.Dispose();
            Assert.AreEqual(LockResult.Acquired, InstanceLock.TryAcquire(dir, out second));
            second.Dispose();
        }

        [Test]
        public void A_Stale_Lock_File_Does_Not_Block()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, InstanceLock.FileName), "left behind by a crash");
            InstanceLock held;
            Assert.AreEqual(LockResult.Acquired, InstanceLock.TryAcquire(dir, out held));
            held.Dispose();
        }

        [Test]
        public void Different_Folders_Do_Not_Share_A_Lock()
        {
            InstanceLock a, b;
            Assert.AreEqual(LockResult.Acquired, InstanceLock.TryAcquire(Path.Combine(dir, "a"), out a));
            Assert.AreEqual(LockResult.Acquired, InstanceLock.TryAcquire(Path.Combine(dir, "b"), out b));
            a.Dispose();
            b.Dispose();
        }

        [Test]
        public void A_Folder_That_Cannot_Be_Locked_Does_Not_Stop_The_App()
        {
            Directory.CreateDirectory(Path.Combine(dir, InstanceLock.FileName));   // a directory sits where the file goes
            InstanceLock held;
            Assert.AreEqual(LockResult.Unavailable, InstanceLock.TryAcquire(dir, out held));
            Assert.IsNull(held);
        }

        [Test]
        public void Dispose_Twice_Is_Harmless()
        {
            InstanceLock held;
            InstanceLock.TryAcquire(dir, out held);
            held.Dispose();
            Assert.DoesNotThrow(held.Dispose);
        }
    }
}
