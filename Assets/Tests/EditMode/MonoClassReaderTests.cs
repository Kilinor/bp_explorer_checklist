using NUnit.Framework;

namespace BPChecklist.Tests
{
    /// <summary>Mono's runtime structures laid out by hand in a fake process image.</summary>
    public class MonoClassReaderTests
    {
        const long Base = 0x200000;
        const long NameStr = Base + 0x101;      // strings in the metadata heap are not aligned
        const long NsStr = Base + 0x10D;
        const long ActiveStr = Base + 0x141;
        const long RoomStr = Base + 0x149;
        const long TimerStr = Base + 0x157;
        const long Klass = Base + 0x400;        // MonoClass
        const long Fields = Base + 0x800;       // MonoClassField[3]
        const long TStatic = Base + 0xA00;      // MonoType (static)
        const long TInst = Base + 0xA20;        // MonoType (instance)
        const long RuntimeInfo = Base + 0xC00;  // MonoClassRuntimeInfo
        const long VTable = Base + 0x1000;      // MonoVTable
        const long Statics = Base + 0x1400;     // static data
        const long Instance = Base + 0x1800;    // the StatsLogger object
        const long Image = Base + 0x3000;
        const long HashEntry = Base + 0x2000;   // a lookup-table entry that also points at the name
        const int VTableSize = 10;

        // the main menu: the class exists, but its fields and vtable have not been set up yet
        static FakeMemory Menu()
        {
            var m = new FakeMemory(Base, 0x4000);
            m.PutAscii(NameStr, "StatsLogger\0");
            m.PutAscii(NsStr, "\0");
            m.PutAscii(ActiveStr, "Active\0");
            m.PutAscii(RoomStr, "_lastRoomID\0");
            m.PutAscii(TimerStr, "_recordTimer\0");

            m.PutLong(Klass, Klass);                    // element_class
            m.PutLong(Klass + 8, Klass);                // cast_class
            m.PutLong(Klass + 0x40, Image);             // image
            m.PutLong(Klass + 0x48, NameStr);           // name
            m.PutLong(Klass + 0x50, NsStr);             // name_space
            m.PutInt(Klass + 0x58, 0x02000123);         // type_token
            m.PutInt(Klass + 0x5C, VTableSize);         // vtable_size

            // something else that points at the name (e.g. a name-cache entry)
            m.PutLong(HashEntry, NameStr);
            m.PutLong(HashEntry + 8, Base + 0x2100);
            return m;
        }

        // a run starts: Mono sets up the fields, the vtable, static data and StatsLogger.Active
        static void StartRun(FakeMemory m, float timer)
        {
            PutField(m, 0, TStatic, ActiveStr, 0);
            PutField(m, 1, TInst, RoomStr, 0x70);
            PutField(m, 2, TInst, TimerStr, 0xB0);
            m.PutInt(TStatic + 8, 0x0016);              // FIELD_ATTRIBUTE_STATIC | public
            m.PutInt(TInst + 8, 0x0001);                // private
            m.PutLong(Klass + 0x98, Fields);            // MonoClass.fields

            m.PutInt(RuntimeInfo, 1);                   // max_domain = 1
            m.PutLong(RuntimeInfo + 8, 0);              // domain 0: none
            m.PutLong(RuntimeInfo + 0x10, VTable);      // domain 1: our vtable
            m.PutLong(Klass + 0xC8, RuntimeInfo);       // MonoClass.runtime_info

            m.PutLong(VTable, Klass);
            m.PutLong(VTable + 0x10, 0x7FF000000000L);  // domain
            m.PutLong(VTable + 0x48 + VTableSize * 8, Statics);   // vtable[vtable_size] = static data

            m.PutLong(Statics, Instance);               // StatsLogger.Active
            m.PutLong(Instance, VTable);                // object header
            m.PutInt(Instance + 0x70, 5);
            m.PutFloat(Instance + 0xB0, timer);
        }

        static void PutField(FakeMemory m, int i, long type, long name, int offset)
        {
            long f = Fields + i * 0x20;
            m.PutLong(f, type);
            m.PutLong(f + 8, name);
            m.PutLong(f + 0x10, Klass);
            m.PutInt(f + 0x18, offset);
        }

        [Test]
        public void Finds_The_Class_And_Rejects_Other_Pointers_To_The_Name()
        {
            var m = Menu();
            var list = MonoClassReader.FindClasses(m, new System.Collections.Generic.List<long> { NameStr }, null);

            Assert.AreEqual(2, list.Count);
            var cls = list.Find(c => c.Rejected == null);
            Assert.IsNotNull(cls);
            Assert.AreEqual(Klass, cls.Klass);
            Assert.AreEqual(0x02000123, cls.Token);
            Assert.AreEqual(VTableSize, cls.VTableSize);
            Assert.AreEqual("", cls.Namespace);

            var other = list.Find(c => c.NamePtrAt == HashEntry);
            Assert.IsNotNull(other.Rejected);
        }

        [Test]
        public void At_The_Menu_Nothing_Is_Resolved_Yet()
        {
            var m = Menu();
            var cls = MonoClassReader.Inspect(m, Klass + 0x48);
            MonoClassReader.Resolve(m, cls);

            Assert.AreEqual(0, cls.Fields.Count);
            Assert.AreEqual(0, cls.VTable);
            Assert.AreEqual(0, cls.StaticCandidates.Count);
            long used;
            Assert.AreEqual(0, MonoClassReader.ActiveInstance(m, cls, 0, out used));
        }

        [Test]
        public void When_A_Run_Starts_Fields_VTable_And_Active_Instance_Are_Found()
        {
            var m = Menu();
            var cls = MonoClassReader.Inspect(m, Klass + 0x48);
            MonoClassReader.Resolve(m, cls);

            StartRun(m, 2.5f);
            MonoClassReader.Resolve(m, cls);

            Assert.AreEqual(3, cls.Fields.Count);
            var active = cls.Field("Active");
            Assert.IsTrue(active.IsStatic);
            Assert.AreEqual(0, active.Offset);
            Assert.AreEqual(0xB0, cls.Field("_recordTimer").Offset);
            Assert.IsFalse(cls.Field("_recordTimer").IsStatic);

            Assert.AreEqual(VTable, cls.VTable);
            CollectionAssert.Contains(cls.StaticCandidates, Statics);

            long used;
            Assert.AreEqual(Instance, MonoClassReader.ActiveInstance(m, cls, active.Offset, out used));
            Assert.AreEqual(Statics, used);

            float t;
            Assert.IsTrue(IgtDiscovery.TryReadFloat(m, Instance + cls.Field("_recordTimer").Offset, out t));
            Assert.AreEqual(2.5f, t);
        }

        const long TTimer = Base + 0xA40;       // MonoType of _recordTimer alone
        const int FloatCode = 0x0C, DoubleCode = 0x0D, IntCode = 0x08;

        // the type record: attrs (private) in the low 16 bits, the type code in the byte above
        static MonoClassCandidate ClassWithTimerType(int typeCode)
        {
            var m = Menu();
            StartRun(m, 1f);
            PutField(m, 2, TTimer, TimerStr, 0xB0);
            m.PutInt(TTimer + 8, 0x0001 | (typeCode << 16));
            var cls = MonoClassReader.Inspect(m, Klass + 0x48);
            MonoClassReader.Resolve(m, cls);
            return cls;
        }

        [Test]
        public void A_Float_Timer_Is_Accepted()
        {
            var cls = ClassWithTimerType(FloatCode);
            var timer = cls.Field("_recordTimer");

            Assert.AreEqual(FloatCode, timer.TypeCode);
            Assert.IsTrue(timer.IsFloat);
            Assert.IsFalse(timer.IsStatic);
            Assert.IsNull(IgtHealth.WrongTypeTimer(new[] { cls }, "_recordTimer"));
        }

        [TestCase(DoubleCode)]
        [TestCase(IntCode)]
        [TestCase(0)]
        public void A_Timer_That_Is_Not_A_Float_Is_Reported(int typeCode)
        {
            var cls = ClassWithTimerType(typeCode);

            var wrong = IgtHealth.WrongTypeTimer(new[] { cls }, "_recordTimer");
            Assert.IsNotNull(wrong);
            Assert.AreEqual(typeCode, wrong.TypeCode);
        }

        [Test]
        public void A_Wrong_Type_Waits_While_Another_Class_May_Be_The_Real_One()
        {
            var wrong = ClassWithTimerType(DoubleCode);

            Assert.IsNull(IgtHealth.WrongTypeTimer(new[] { wrong, new MonoClassCandidate() }, "_recordTimer"));
            Assert.IsNull(IgtHealth.WrongTypeTimer(new[] { wrong, ClassWithTimerType(FloatCode) }, "_recordTimer"));
        }

        [Test]
        public void Active_Null_Means_No_Instance()
        {
            var m = Menu();
            var cls = MonoClassReader.Inspect(m, Klass + 0x48);
            StartRun(m, 1f);
            MonoClassReader.Resolve(m, cls);
            m.PutLong(Statics, 0);                      // back at the menu: Active = null

            long used;
            Assert.AreEqual(0, MonoClassReader.ActiveInstance(m, cls, 0, out used));
        }

        // ---- IL2CPP: Il2CppClass { image, gc_desc, name, namespaze, ... }, FieldInfo { name, type, parent, offset }

        const long BackingStr = Base + 0x181;   // "<Active>k__BackingField"
        const long K2 = Base + 0x2400;          // Il2CppClass
        const long Fields2 = Base + 0x2800;     // FieldInfo[3]
        const long Static2 = Base + 0x2C00;     // static_fields
        const long Inst2 = Base + 0x2E00;       // the object: first field is the Il2CppClass pointer

        static FakeMemory Il2CppMenu()
        {
            var m = new FakeMemory(Base, 0x4000);
            m.PutAscii(NameStr, "StatsLogger\0");
            m.PutAscii(NsStr, "\0");
            m.PutAscii(BackingStr, "<Active>k__BackingField\0");
            m.PutAscii(RoomStr, "_lastRoomID\0");
            m.PutAscii(TimerStr, "_recordTimer\0");

            m.PutLong(K2, Image);                       // image
            m.PutLong(K2 + 0x10, NameStr);              // name
            m.PutLong(K2 + 0x18, NsStr);                // namespaze
            m.PutLong(K2 + 0x40, K2);                   // element_class
            m.PutLong(K2 + 0x48, K2);                   // castClass
            m.PutLong(K2 + 0x78, K2);                   // klass
            return m;
        }

        static void Il2CppStartRun(FakeMemory m, float timer)
        {
            PutIl2CppField(m, 0, BackingStr, TStatic, 0);
            PutIl2CppField(m, 1, RoomStr, TInst, 0x70);
            PutIl2CppField(m, 2, TimerStr, TTimer, 0xB0);
            m.PutInt(TTimer + 8, 0x0001 | (FloatCode << 16));
            m.PutInt(TStatic + 8, 0x0011);              // static | private
            m.PutInt(TInst + 8, 0x0001);
            m.PutLong(K2 + 0x80, Fields2);              // fields
            m.PutLong(K2 + 0xB8, Static2);              // static_fields

            m.PutLong(Static2, Inst2);                  // <Active>k__BackingField
            m.PutLong(Inst2, K2);                       // Il2CppObject.klass
            m.PutFloat(Inst2 + 0xB0, timer);
        }

        static void PutIl2CppField(FakeMemory m, int i, long name, long type, int offset)
        {
            long f = Fields2 + i * 0x20;
            m.PutLong(f, name);
            m.PutLong(f + 8, type);
            m.PutLong(f + 0x10, K2);
            m.PutInt(f + 0x18, offset);
        }

        [Test]
        public void Il2Cpp_Class_Is_Recognised()
        {
            var cls = MonoClassReader.Inspect(Il2CppMenu(), K2 + 0x10);
            Assert.IsNull(cls.Rejected);
            Assert.IsTrue(cls.Il2Cpp);
            Assert.AreEqual(K2, cls.Klass);
            Assert.AreEqual("", cls.Namespace);
        }

        [Test]
        public void Il2Cpp_Run_Start_Finds_Backing_Field_And_Active_Instance()
        {
            var m = Il2CppMenu();
            var cls = MonoClassReader.Inspect(m, K2 + 0x10);
            MonoClassReader.Resolve(m, cls);
            Assert.IsFalse(cls.Ready);                  // menu: no fields yet

            Il2CppStartRun(m, 4.75f);
            MonoClassReader.Resolve(m, cls);
            Assert.IsTrue(cls.Ready);

            var active = cls.StaticStorage("Active");
            Assert.IsNotNull(active);
            Assert.AreEqual("<Active>k__BackingField", active.Name);
            Assert.AreEqual(0xB0, cls.Field("_recordTimer").Offset);
            Assert.IsTrue(cls.Field("_recordTimer").IsFloat);

            long used;
            Assert.AreEqual(Inst2, MonoClassReader.ActiveInstance(m, cls, active.Offset, out used));
            Assert.AreEqual(Static2, used);
            Assert.AreEqual(Static2, cls.PreferredStatic);

            float t;
            Assert.IsTrue(IgtDiscovery.TryReadFloat(m, Inst2 + 0xB0, out t));
            Assert.AreEqual(4.75f, t);
        }

        [Test]
        public void ReadAscii_Stops_At_The_Terminator_And_Rejects_Binary()
        {
            var m = Menu();
            Assert.AreEqual("StatsLogger", MonoClassReader.ReadAscii(m, NameStr, 64));
            Assert.IsNull(MonoClassReader.ReadAscii(m, Klass + 0x58, 64));   // token bytes 23 01 00 02: not text
            Assert.IsNull(MonoClassReader.ReadAscii(m, 0, 64));
        }
    }
}
