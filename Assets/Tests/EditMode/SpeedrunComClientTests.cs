using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BPChecklist.Tests
{
    /// <summary>
    /// Steps the real lookup coroutine by hand: its requests are never run, each reply is put in place instead, so
    /// there is no network. Only paths that end without writing the cache are covered, to leave the data folder alone.
    /// </summary>
    public class SpeedrunComClientTests
    {
        const float QuickRetry = 0.5f;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        GameObject go;
        Type type;
        Component client;
        SrcSettings settings;
        IEnumerator lookup;

        [SetUp]
        public void SetUp()
        {
            type = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            go = new GameObject("src");
            client = go.AddComponent(type);   // Awake does not run in edit mode, so nothing is loaded from disk
            settings = new SrcSettings { user = "Old" };
            var result = new SrcResult
            {
                gameId = "g",
                categoryId = "c",
                forGame = settings.game,
                forCategory = settings.category,
                forSubcategories = SpeedrunCom.SubcategoriesKey(settings.EffectiveSubcategories())
            };
            type.GetProperty("Settings").SetValue(client, settings);
            type.GetProperty("Result").SetValue(client, result);
            lookup = (IEnumerator)type.GetMethod("Lookup", Private).Invoke(client, null);
            Assert.IsTrue(lookup.MoveNext()); // asks for the world record
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(go);
        }

        bool Reply(string body, string error = null)
        {
            type.GetField("body", Private).SetValue(client, body);
            type.GetField("error", Private).SetValue(client, error);
            return lookup.MoveNext();
        }

        // what SetUser does to a lookup in progress, without saving the settings file
        void Rename()
        {
            settings.user = "New";
            type.GetField("nextRefresh", Private).SetValue(client, QuickRetry);
        }

        void AssertRetriesSoon()
        {
            Assert.AreEqual(QuickRetry, (float)type.GetField("nextRefresh", Private).GetValue(client));
            Assert.AreEqual("Looking up shortly", (string)type.GetProperty("Status").GetValue(client));
            Assert.IsFalse((bool)type.GetProperty("Busy").GetValue(client));
        }

        const string NoRecord = @"{""data"":{""runs"":[]}}";
        const string OldUser = @"{""data"":[{""id"":""u1"",""names"":{""international"":""Old""}}]}";

        [Test]
        public void A_Name_Changed_During_The_User_Request_Is_Retried_Soon()
        {
            Assert.IsTrue(Reply(NoRecord));   // asks for the user
            Rename();
            Assert.IsFalse(Reply(OldUser));
            AssertRetriesSoon();
        }

        [Test]
        public void A_Name_Changed_During_The_World_Record_Request_Is_Retried_Soon()
        {
            Rename();
            Assert.IsFalse(Reply(NoRecord));
            AssertRetriesSoon();
        }

        [Test]
        public void A_Failure_For_The_Old_Name_Does_Not_Delay_The_New_One()
        {
            Assert.IsTrue(Reply(NoRecord));   // asks for the user
            Assert.IsTrue(Reply(OldUser));    // asks for the personal bests
            Rename();
            Assert.IsFalse(Reply(null, "speedrun.com: request failed"));
            AssertRetriesSoon();
        }

        const int Cap = 4 * 1024 * 1024;

        // #173: these run the real request, against a local file
        IEnumerator GetFile(string reply)
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, reply);
                var get = (IEnumerator)type.GetMethod("Get", Private).Invoke(client, new object[] { new Uri(path).AbsoluteUri });
                while (get.MoveNext())
                {
                    var request = (AsyncOperation)get.Current;
                    while (!request.isDone) yield return null;
                }
            }
            finally { File.Delete(path); }
        }

        object Field(string name) { return type.GetField(name, Private).GetValue(client); }

        [UnityTest]
        public IEnumerator A_Reply_Over_The_Cap_Is_A_Lookup_Error()
        {
            yield return GetFile(new string('a', Cap + 1));
            Assert.IsNull(Field("body"));
            Assert.AreEqual("speedrun.com: reply too large", Field("error"));
        }

        [UnityTest]
        public IEnumerator A_Reply_Up_To_The_Cap_Is_Read_Whole()
        {
            foreach (string reply in new[] { "{\"name\":\"Zo\u00eb\"}", new string('a', Cap) })
            {
                yield return GetFile(reply);
                Assert.IsNull(Field("error"));
                Assert.AreEqual(reply, Field("body"));
            }
        }

        // the tests above pass even if the download carries on, so the handler is asked itself
        [Test]
        public void The_Download_Stops_At_The_Cap()
        {
            var capped = type.GetNestedType("CappedDownload", BindingFlags.NonPublic);
            using (var reply = (IDisposable)Activator.CreateInstance(capped, true))
            {
                var receive = capped.GetMethod("ReceiveData", Private);
                var block = new byte[Cap];
                Assert.IsTrue((bool)receive.Invoke(reply, new object[] { block, Cap }));
                Assert.IsFalse((bool)receive.Invoke(reply, new object[] { block, 1 }));
            }
        }
    }
}
