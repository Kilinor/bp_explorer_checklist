using System.Collections.Generic;

namespace BPChecklist
{
    /// <summary>What the IGT reader is doing. The header shows this, not the status text.</summary>
    public enum IgtState { Off, Starting, WaitingForGame, Searching, WaitingForClass, Standby, Reading, Error }

    /// <summary>Tells normal waiting apart from failures that will not go away by themselves.</summary>
    public static class IgtHealth
    {
        /// <summary>How long a run may be timed with the timer's class still not found before that is an error.</summary>
        public const float ClassGraceSeconds = 60f;

        public static bool ClassMissing(IgtState state)
        {
            return state == IgtState.Searching || state == IgtState.WaitingForClass;
        }

        /// <summary>The state to show, given for how long a run has been timed while the class was missing.</summary>
        public static IgtState Shown(IgtState state, float runningWithoutClass)
        {
            return ClassMissing(state) && runningWithoutClass >= ClassGraceSeconds ? IgtState.Error : state;
        }

        /// <summary>
        /// Every class found has its fields set up and none has the timer, so it was renamed or removed. A class
        /// without fields yet may still turn out to be the right one.
        /// </summary>
        public static bool TimerFieldMissing(IList<MonoClassCandidate> classes, string timerField)
        {
            bool any = false;
            foreach (var c in classes)
            {
                if (c.Rejected != null) continue;
                if (c.Fields.Count == 0 || c.Field(timerField) != null) return false;
                any = true;
            }
            return any;
        }

        /// <summary>
        /// The timer field of a class that has it as something other than a float (a game update changed it), when no
        /// class found has it as a float and none is still without fields. Null otherwise.
        /// </summary>
        public static MonoField WrongTypeTimer(IList<MonoClassCandidate> classes, string timerField)
        {
            MonoField wrong = null;
            foreach (var c in classes)
            {
                if (c.Rejected != null) continue;
                if (c.Fields.Count == 0) return null;
                var f = c.Field(timerField);
                if (f == null) continue;
                if (f.IsFloat) return null;
                wrong = f;
            }
            return wrong;
        }

        /// <summary>The short header label.</summary>
        public static string Label(IgtState state)
        {
            switch (state)
            {
                case IgtState.Error: return "IGT error";
                case IgtState.WaitingForGame: return "Waiting for game";
                case IgtState.Searching: return "Finding IGT";
                case IgtState.Reading: return "IGT live";
                case IgtState.Off: return "IGT off";
                default: return "IGT standby";
            }
        }
    }
}
