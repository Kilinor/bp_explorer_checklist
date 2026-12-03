using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class PbFileTests
    {
        string dir, path;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "bp_pb_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "pb.json");
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(dir, true);
        }

        // the test assembly has no engine references, so the file format here is just the number
        PbFile Open(Func<string, PersonalBest> parse = null)
        {
            var file = new PbFile(path,
                parse ?? (t => t.Length == 0 ? null : new PersonalBest { rta = double.Parse(t, CultureInfo.InvariantCulture) }),
                b => b.rta.ToString(CultureInfo.InvariantCulture));
            file.Load();
            return file;
        }

        static PersonalBest Run(double rta) { return new PersonalBest { rta = rta }; }

        [Test]
        public void Missing_File_Is_Known_And_First_Run_Is_Stored()
        {
            var file = Open();
            Assert.IsFalse(file.Unknown);
            Assert.IsNull(file.Best);
            Assert.IsTrue(file.Record(Run(100)));
            Assert.AreEqual("100", File.ReadAllText(path));
        }

        [Test]
        public void Only_A_Faster_Run_Replaces_The_Best()
        {
            File.WriteAllText(path, "100");
            var file = Open();
            Assert.IsFalse(file.Record(Run(120)));
            Assert.AreEqual("100", File.ReadAllText(path));
            Assert.IsTrue(file.Record(Run(90)));
            Assert.AreEqual("90", File.ReadAllText(path));
        }

        [Test]
        public void Unreadable_File_Is_Left_Untouched()
        {
            File.WriteAllText(path, "100");
            PbFile file;
            // an exclusive handle makes the read fail, as when another program holds the file
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                file = Open();
                Assert.IsTrue(file.Unknown);
                Assert.IsFalse(file.Record(Run(500)));
                file.Clear();
            }
            Assert.AreEqual("100", File.ReadAllText(path));
        }

        [Test]
        public void Load_Is_Retried_Before_Recording()
        {
            File.WriteAllText(path, "100");
            PbFile file;
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                file = Open();
            Assert.IsTrue(file.Unknown);

            Assert.IsFalse(file.Record(Run(500)));   // slower than the best that can be read now
            Assert.IsFalse(file.Unknown);
            Assert.AreEqual(100, file.Best.rta);
            Assert.AreEqual("100", File.ReadAllText(path));
        }

        [Test]
        public void Locked_Backup_Is_Loaded_Again_Before_Recording()
        {
            File.WriteAllText(path + ".bak", "100");
            PbFile file;
            using (new FileStream(path + ".bak", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                file = Open();
            Assert.IsTrue(file.Unknown);

            Assert.IsFalse(file.Record(Run(500)));   // slower than the best in the backup
            Assert.AreEqual(100, file.Best.rta);
            Assert.AreEqual("100", File.ReadAllText(path + ".bak"));
        }

        [Test]
        public void Empty_File_Is_Copied_Aside_Before_Writing()
        {
            File.WriteAllText(path, "");
            var file = Open();
            Assert.IsTrue(file.Unknown);
            Assert.IsTrue(file.Record(Run(500)));
            Assert.AreEqual("", File.ReadAllText(path + ".corrupt"));
            Assert.AreEqual("500", File.ReadAllText(path));
        }

        [Test]
        public void Earlier_Corrupt_Copies_Are_Kept()
        {
            File.WriteAllText(path + ".corrupt", "first");
            File.WriteAllText(path, "second {");
            var file = Open();
            Assert.IsTrue(file.Unknown);
            Assert.IsTrue(file.Record(Run(500)));
            Assert.AreEqual("first", File.ReadAllText(path + ".corrupt"));
            Assert.AreEqual("second {", File.ReadAllText(path + ".corrupt1"));
        }

        [Test]
        public void Zero_Time_Counts_As_Corrupt()
        {
            File.WriteAllText(path, "0");
            Assert.IsTrue(Open().Unknown);
        }

        [Test]
        public void Damaged_File_Falls_Back_To_The_Previous_Best()
        {
            Open().Record(Run(100));
            Open().Record(Run(90));                 // 100 is now in pb.json.bak
            File.WriteAllText(path, "");
            var file = Open();
            Assert.IsFalse(file.Unknown);
            Assert.AreEqual(100, file.Best.rta);
        }

        [Test]
        public void Clear_Also_Removes_The_Backup()
        {
            Open().Record(Run(100));
            var file = Open();
            file.Record(Run(90));
            file.Clear();
            Assert.IsNull(Open().Best);
        }

        [Test]
        public void Clear_Deletes_A_Loaded_Best()
        {
            File.WriteAllText(path, "100");
            var file = Open();
            file.Clear();
            Assert.IsNull(file.Best);
            Assert.IsFalse(File.Exists(path));
        }
    }
}
