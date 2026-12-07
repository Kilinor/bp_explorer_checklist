using System;
using System.IO;

namespace BPChecklist
{
    /// <summary>
    /// The auto-detected save folder. Searching reads several folders and Steam's library list, so it is done once, then
    /// again only when the folder has gone. While there is none to find, it is looked for every 10 s.
    /// </summary>
    public sealed class SaveFolderCache
    {
        const float SearchAgainSeconds = 10f;

        readonly Func<string> search;
        string folder;
        float nextSearch;

        public SaveFolderCache(Func<string> search) { this.search = search; }

        public string Get(float now)
        {
            if (folder != null && Directory.Exists(folder)) return folder;
            if (folder == null && now < nextSearch) return null;
            folder = search();
            nextSearch = now + SearchAgainSeconds;
            return folder;
        }

        /// <summary>Search again at the next Get, e.g. because the user asked for a re-read.</summary>
        public void Forget()
        {
            folder = null;
            nextSearch = 0f;
        }
    }
}
