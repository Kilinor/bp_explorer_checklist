using System;
using System.IO;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class SafeFileTests
    {
        string dir, path, bak;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "bp_save_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "progress.json");
            bak = path + ".bak";
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(dir, true);
        }

        // valid contents here are "ok:<something>"
        GuardedFile<string> Open()
        {
            var file = new GuardedFile<string>(path, t => t.StartsWith("ok:") ? t : null, v => v);
            file.Load();
            return file;
        }

        [Test]
        public void Write_Keeps_The_Previous_Version_As_Backup()
        {
            SafeFile.WriteAllText(path, "one");
            Assert.AreEqual("one", File.ReadAllText(path));
            Assert.IsFalse(File.Exists(bak));

            SafeFile.WriteAllText(path, "two");
            SafeFile.WriteAllText(path, "three");
            Assert.AreEqual("three", File.ReadAllText(path));
            Assert.AreEqual("two", File.ReadAllText(bak));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }

        [Test]
        public void Bytes_Are_Written_The_Same_Way()
        {
            SafeFile.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            SafeFile.WriteAllBytes(path, new byte[] { 4, 5 });
            CollectionAssert.AreEqual(new byte[] { 4, 5 }, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(bak));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }

        [Test]
        public void Without_A_Backup_The_File_Is_Still_Replaced_In_One_Step()
        {
            SafeFile.WriteAllText(path, "one", false);
            SafeFile.WriteAllText(path, "two", false);
            Assert.AreEqual("two", File.ReadAllText(path));
            Assert.IsFalse(File.Exists(bak));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }

        [Test]
        public void Failed_Write_Leaves_The_File_Intact()
        {
            File.WriteAllText(path, "old");
            Directory.CreateDirectory(path + ".tmp");   // the temp file can't be created
            Assert.Catch(() => SafeFile.WriteAllText(path, "new"));
            Assert.AreEqual("old", File.ReadAllText(path));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void A_Link_At_The_Temp_Path_Is_Not_Written_Through(bool targetExists)
        {
            if (System.IO.Path.DirectorySeparatorChar == '\\') Assert.Ignore("needs ln to make the link");
            string other = path + ".other";
            if (targetExists) File.WriteAllText(other, "mine");
            using (var ln = System.Diagnostics.Process.Start("ln", "-s \"" + other + "\" \"" + path + ".tmp\"")) ln.WaitForExit();

            SafeFile.WriteAllText(path, "new");

            Assert.AreEqual(targetExists ? "mine" : null, File.Exists(other) ? File.ReadAllText(other) : null);
            Assert.AreEqual("new", File.ReadAllText(path));
            Assert.AreEqual((FileAttributes)0, File.GetAttributes(path) & FileAttributes.ReparsePoint, "the file is not the link");
        }

        [Test]
        public void A_Temp_File_Left_By_A_Crash_Does_Not_Block_The_Next_Save()
        {
            File.WriteAllText(path + ".tmp", "half");
            SafeFile.WriteAllText(path, "new");
            Assert.AreEqual("new", File.ReadAllText(path));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }

        [Test]
        public void Delete_Removes_Backup_Too()
        {
            SafeFile.WriteAllText(path, "one");
            SafeFile.WriteAllText(path, "two");
            SafeFile.Delete(path);
            Assert.IsFalse(File.Exists(path));
            Assert.IsFalse(File.Exists(bak));
        }

        [Test]
        public void No_Files_Is_Not_Lost_Data()
        {
            var file = Open();
            Assert.IsNull(file.Value);
            Assert.IsFalse(file.Lost);
        }

        [Test]
        public void Truncated_File_Falls_Back_And_Keeps_The_Good_Backup()
        {
            File.WriteAllText(path, "");
            File.WriteAllText(bak, "ok:old");
            var file = Open();
            Assert.AreEqual("ok:old", file.Value);
            Assert.AreEqual(FileState.Corrupt, file.State);
            Assert.IsFalse(file.Lost);

            Assert.IsTrue(file.Write("ok:new"));
            Assert.AreEqual("ok:new", File.ReadAllText(path));
            Assert.AreEqual("ok:old", File.ReadAllText(bak));       // not replaced by the damaged file
            Assert.AreEqual("", File.ReadAllText(path + ".corrupt"));
        }

        [Test]
        public void Missing_File_Falls_Back_To_Backup()
        {
            File.WriteAllText(bak, "ok:old");
            Assert.AreEqual("ok:old", Open().Value);
        }

        [Test]
        public void Both_Damaged_Are_Reported_And_Kept()
        {
            File.WriteAllText(path, "junk");
            File.WriteAllText(bak, "more junk");
            var file = Open();
            Assert.IsTrue(file.Lost);

            Assert.IsTrue(file.Write("ok:fresh"));
            Assert.AreEqual("junk", File.ReadAllText(path + ".corrupt"));
            Assert.AreEqual("more junk", File.ReadAllText(bak + ".corrupt"));
        }

        // the main file holds no value and the backup is held by another program while loading
        void Load_With_Locked_Backup_Leaves_Both_Files_Alone(string primary)
        {
            if (primary != null) File.WriteAllText(path, primary);
            File.WriteAllText(bak, "ok:good");
            GuardedFile<string> file;
            using (new FileStream(bak, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                file = Open();

            Assert.AreEqual(FileState.Unreadable, file.State);
            Assert.IsTrue(file.Lost);
            Assert.IsFalse(file.Write("ok:empty"));                // still refused once it is free again
            Assert.AreEqual("ok:good", File.ReadAllText(bak));
            Assert.IsFalse(File.Exists(bak + ".corrupt"));
            Assert.IsFalse(File.Exists(path + ".corrupt"));
            Assert.AreEqual(primary != null, File.Exists(path));
            if (primary != null) Assert.AreEqual(primary, File.ReadAllText(path));

            file.Load();                                           // a later load gets the data back
            Assert.AreEqual("ok:good", file.Value);
        }

        [Test]
        public void Locked_Backup_With_Missing_File_Is_Not_Written_Over()
        {
            Load_With_Locked_Backup_Leaves_Both_Files_Alone(null);
        }

        [Test]
        public void Locked_Backup_With_Damaged_File_Is_Not_Written_Over()
        {
            Load_With_Locked_Backup_Leaves_Both_Files_Alone("junk");
        }

        [Test]
        public void Unreadable_File_Is_Not_Written_Over()
        {
            File.WriteAllText(path, "ok:newest");
            File.WriteAllText(bak, "ok:older");
            GuardedFile<string> file;
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                file = Open();

            Assert.AreEqual(FileState.Unreadable, file.State);
            Assert.AreEqual("ok:older", file.Value);
            Assert.IsFalse(file.Write("ok:mine"));                 // still refused once it is free again
            Assert.AreEqual("ok:newest", File.ReadAllText(path));
            Assert.AreEqual("ok:older", File.ReadAllText(bak));
        }
    }
}
