using System;

namespace BPChecklist
{
    /// <summary>
    /// The "+1:23" shown in the current step's split column. It only shows whole seconds, so the text is rebuilt when the
    /// whole second, the row or the shown/hidden state changes, not every frame.
    /// </summary>
    public class LiveSegmentText
    {
        object row;
        bool shown;
        long second = -1;
        bool valid;

        /// <summary>Forget what was last given out; call when something else may have rewritten the text.</summary>
        public void Reset() { valid = false; row = null; }

        /// <summary>The new text, or null when it is the same as last time. `format` is only called when a new text is built.</summary>
        public string Next(object rowKey, bool show, float seconds, Func<float, string> format)
        {
            long whole = show ? (long)Math.Floor(Math.Max(0f, seconds)) : -1;
            if (valid && ReferenceEquals(row, rowKey) && shown == show && second == whole) return null;
            valid = true;
            row = rowKey;
            shown = show;
            second = whole;
            return show ? "+" + format(seconds) : "";
        }
    }
}
