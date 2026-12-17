using System;
using System.IO;

namespace BPChecklist
{
    /// <summary>The editable copy of the checklist in the data folder (checklist.json).</summary>
    public static class DefinitionStore
    {
        /// <summary>
        /// The file's text. When the file is missing, or has nothing in it (a write that was cut off), the built-in text is
        /// written there atomically and returned. A file with contents is never touched, even if it does not parse: that
        /// is the user's to repair. Null when there is no file and no built-in text.
        /// </summary>
        public static string ReadOrCreate(string path, Func<string> builtIn)
        {
            if (File.Exists(path))
            {
                string text = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            string fallback = builtIn != null ? builtIn() : null;
            if (string.IsNullOrEmpty(fallback)) return null;
            SafeFile.WriteAllText(path, fallback);
            return fallback;
        }
    }
}
