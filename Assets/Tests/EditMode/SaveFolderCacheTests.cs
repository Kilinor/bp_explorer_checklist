using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    public class SaveFolderCacheTests
    {
        string dir;
        string answer;
        int searches;
        SaveFolderCache cache;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            answer = dir;
            searches = 0;
            cache = new SaveFolderCache(Search);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        [Test]
        public void A_Folder_Once_Found_Is_Not_Searched_For_Again()
        {
            Assert.AreEqual(dir, cache.Get(0f));
            Assert.AreEqual(dir, cache.Get(1f));
            Assert.AreEqual(dir, cache.Get(600f));
            Assert.AreEqual(1, searches);
        }

        [Test]
        public void A_Folder_That_Has_Gone_Is_Searched_For_At_Once()
        {
            cache.Get(0f);
            Directory.Delete(dir);
            answer = null;

            Assert.IsNull(cache.Get(1f));
            Assert.AreEqual(2, searches);
        }

        [Test]
        public void While_There_Is_No_Folder_The_Search_Is_Spaced_Out()
        {
            answer = null;
            cache.Get(0f);
            cache.Get(1f);
            cache.Get(9f);
            Assert.AreEqual(1, searches);

            answer = dir;
            Assert.AreEqual(dir, cache.Get(10f));
        }

        [Test]
        public void Forget_Searches_Again_Without_Waiting()
        {
            answer = null;
            cache.Get(0f);
            answer = dir;
            cache.Forget();

            Assert.AreEqual(dir, cache.Get(1f));
        }

        // BPSaveMonitor is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
        // Awake never runs in edit mode: no files and no polling.
        [Test]
        public void The_Monitor_Searches_Once_Until_A_Re_Read_Is_Asked_For()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = Type.GetType("BPChecklist.BPSaveMonitor, Assembly-CSharp", true);
            var host = new GameObject("SaveFolderCacheTests");
            try
            {
                Component monitor = host.AddComponent(type);
                object settings = Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true);
                type.GetField("settings", hidden).SetValue(monitor, settings);
                type.GetField("autoFolder", hidden).SetValue(monitor, cache);
                MethodInfo resolve = type.GetMethod("ResolveSavePath", hidden);

                resolve.Invoke(monitor, null);
                Assert.AreEqual(Path.Combine(dir, BPSaveReader.DefaultFileName), resolve.Invoke(monitor, null));
                Assert.AreEqual(1, searches);

                type.GetMethod("ForceReload").Invoke(monitor, null);
                resolve.Invoke(monitor, null);
                Assert.AreEqual(2, searches);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        string Search()
        {
            searches++;
            return answer;
        }
    }
}
