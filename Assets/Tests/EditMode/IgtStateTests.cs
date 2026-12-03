using System.Collections.Generic;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class IgtStateTests
    {
        static MonoClassCandidate Class(params string[] fields)
        {
            var c = new MonoClassCandidate();
            foreach (var name in fields) c.Fields.Add(new MonoField { Name = name });
            return c;
        }

        static bool Missing(params MonoClassCandidate[] classes)
        {
            return IgtHealth.TimerFieldMissing(new List<MonoClassCandidate>(classes), "_recordTimer");
        }

        [Test]
        public void A_Class_With_Fields_But_No_Timer_Is_Reported()
        {
            Assert.IsTrue(Missing(Class("Active", "_renamedTimer")));
            Assert.IsTrue(Missing(Class("Active"), new MonoClassCandidate { Rejected = "not a class" }));
        }

        [Test]
        public void Normal_Waiting_Is_Not_A_Missing_Timer()
        {
            Assert.IsFalse(Missing());
            Assert.IsFalse(Missing(new MonoClassCandidate { Rejected = "not a class" }));
            Assert.IsFalse(Missing(Class()));                                       // fields not set up yet
            Assert.IsFalse(Missing(Class("Active"), Class()));                      // the other may be the real one
            Assert.IsFalse(Missing(Class("Active"), Class("Active", "_recordTimer")));
        }

        [Test]
        public void A_Class_Still_Missing_A_Minute_Into_A_Run_Is_An_Error()
        {
            foreach (var state in new[] { IgtState.Searching, IgtState.WaitingForClass })
            {
                Assert.AreEqual(state, IgtHealth.Shown(state, 0f));
                Assert.AreEqual(state, IgtHealth.Shown(state, IgtHealth.ClassGraceSeconds - 1f));
                Assert.AreEqual(IgtState.Error, IgtHealth.Shown(state, IgtHealth.ClassGraceSeconds));
            }
            Assert.AreEqual(IgtState.WaitingForGame, IgtHealth.Shown(IgtState.WaitingForGame, 600f));
            Assert.AreEqual(IgtState.Standby, IgtHealth.Shown(IgtState.Standby, 600f));
        }

        [Test]
        public void Header_Labels()
        {
            Assert.AreEqual("IGT error", IgtHealth.Label(IgtState.Error));
            Assert.AreEqual("Waiting for game", IgtHealth.Label(IgtState.WaitingForGame));
            Assert.AreEqual("Finding IGT", IgtHealth.Label(IgtState.Searching));
            Assert.AreEqual("IGT standby", IgtHealth.Label(IgtState.WaitingForClass));
            Assert.AreEqual("IGT live", IgtHealth.Label(IgtState.Reading));
        }
    }
}
