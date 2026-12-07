using System;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class WindowCacheTests
    {
        IntPtr window;
        int lookups;
        WindowCache cache;

        [SetUp]
        public void SetUp()
        {
            window = new IntPtr(1);
            lookups = 0;
            cache = new WindowCache(() => { lookups++; return window; }, handle => handle == window);
        }

        [Test]
        public void A_Found_Window_Is_Not_Searched_For_On_Every_Sample()
        {
            for (int i = 0; i < 30; i++) Assert.AreEqual(window, cache.Get(10.0 + i / 30.0));
            Assert.AreEqual(1, lookups);
        }

        [Test]
        public void A_Window_That_Has_Gone_Is_Searched_For_At_Once()
        {
            cache.Get(10.0);
            window = new IntPtr(2);
            Assert.AreEqual(window, cache.Get(10.1));
            Assert.AreEqual(2, lookups);
        }

        [Test]
        public void A_Missing_Window_Is_Searched_For_Only_Every_Few_Seconds()
        {
            window = IntPtr.Zero;
            Assert.AreEqual(IntPtr.Zero, cache.Get(10.0));
            window = new IntPtr(3);
            Assert.AreEqual(IntPtr.Zero, cache.Get(10.0 + WindowCache.LookupSeconds / 2));
            Assert.AreEqual(1, lookups);
            Assert.AreEqual(window, cache.Get(10.0 + WindowCache.LookupSeconds));
            Assert.AreEqual(2, lookups);
        }
    }
}
