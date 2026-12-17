using System;
using System.IO;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    /// <summary>checklist.json: the editable copy of the built-in checklist (#144).</summary>
    public class DefinitionStoreTests
    {
        string dir, path;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "bp_definition_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "checklist.json");
        }

        [TearDown]
        public void TearDown() { Directory.Delete(dir, true); }

        [Test]
        public void A_Missing_File_Is_Made_From_The_Built_In_Checklist()
        {
            Assert.AreEqual("built-in", DefinitionStore.ReadOrCreate(path, () => "built-in"));
            Assert.AreEqual("built-in", File.ReadAllText(path));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }

        [Test]
        public void An_Empty_File_From_A_Cut_Off_Write_Is_Made_Again()
        {
            File.WriteAllText(path, "");
            Assert.AreEqual("built-in", DefinitionStore.ReadOrCreate(path, () => "built-in"));
            Assert.AreEqual("built-in", File.ReadAllText(path));
        }

        [Test]
        public void A_File_With_Only_Spaces_Is_Made_Again()
        {
            File.WriteAllText(path, "  \r\n ");
            Assert.AreEqual("built-in", DefinitionStore.ReadOrCreate(path, () => "built-in"));
        }

        [Test]
        public void A_File_With_Contents_Is_Never_Touched()
        {
            File.WriteAllText(path, "{\"title\": \"mine\"");   // a typo by hand: the user's to repair
            bool asked = false;
            Assert.AreEqual("{\"title\": \"mine\"", DefinitionStore.ReadOrCreate(path, () => { asked = true; return "built-in"; }));
            Assert.AreEqual("{\"title\": \"mine\"", File.ReadAllText(path));
            Assert.IsFalse(asked);
        }

        [Test]
        public void Without_A_Built_In_Checklist_Nothing_Is_Written()
        {
            Assert.IsNull(DefinitionStore.ReadOrCreate(path, () => null));
            Assert.IsNull(DefinitionStore.ReadOrCreate(path, null));
            Assert.IsFalse(File.Exists(path));
        }
    }
}
