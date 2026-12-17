using System;
using System.IO;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    /// <summary>Debug mode's daily decrypted copy of the save (#143).</summary>
    public class SaveBackupTests
    {
        string dir;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "bp_save_backup_" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        [Test]
        public void Files_Are_Named_By_Date_Slot_And_Day()
        {
            Assert.AreEqual("2026-12-15_BluePrint3_day007.txt",
                SaveBackup.FileName(new DateTime(2026, 12, 15, 18, 40, 0), "BluePrint3", 7));
            Assert.AreEqual("2026-01-02_BluePrint_day123.txt",
                SaveBackup.FileName(new DateTime(2026, 1, 2), "BluePrint", 123));
        }

        [Test]
        public void An_Empty_Working_Folder_Means_The_Data_Folder()
        {
            Assert.AreEqual(Path.Combine("data", "save_backups"), SaveBackup.Folder("", "data"));
            Assert.AreEqual(Path.Combine("data", "save_backups"), SaveBackup.Folder("   ", "data"));
            Assert.AreEqual("/tmp/bp", SaveBackup.Folder(" \"/tmp/bp\" ", "data"));
        }

        [Test]
        public void A_Day_Is_Written_And_A_Second_Read_Of_It_Replaces_It()
        {
            var when = new DateTime(2026, 12, 15, 18, 40, 0);
            string first = SaveBackup.Write(dir, when, "BluePrint3", 2, "{\"day\":2,\"a\":1}");
            string again = SaveBackup.Write(dir, when, "BluePrint3", 2, "{\"day\":2,\"a\":2}");
            SaveBackup.Write(dir, when, "BluePrint3", 3, "{\"day\":3}");

            Assert.AreEqual(first, again);
            Assert.AreEqual("{\"day\":2,\"a\":2}", File.ReadAllText(first));
            Assert.AreEqual(2, Directory.GetFiles(dir).Length);   // day 2 and day 3, no .tmp or .bak left behind
        }

        [Test]
        public void A_Write_That_Fails_Keeps_The_Earlier_Copy_Of_The_Day()
        {
            var when = new DateTime(2026, 12, 15, 18, 40, 0);
            string path = SaveBackup.Write(dir, when, "BluePrint3", 2, "first");
            Directory.CreateDirectory(path + ".tmp");   // the temp file can't be created
            Assert.Catch(() => SaveBackup.Write(dir, when, "BluePrint3", 2, "second"));
            Assert.AreEqual("first", File.ReadAllText(path));
        }
    }
}
