using System;
using System.Collections.Generic;
using System.Text;

namespace BPChecklist
{
    /// <summary>A field of a Mono class, read from its MonoClassField array.</summary>
    public sealed class MonoField
    {
        public string Name;
        public int Offset;       // instance fields: from the object start (includes the 16-byte header); static: into the static data
        public bool IsStatic;
        public bool IsLiteral;   // const: has no storage
        public int TypeCode;     // ECMA-335 element type (0x0C float, 0x0D double...); 0 if the type record couldn't be read
        public bool IsFloat { get { return TypeCode == 0x0C; } }
    }

    /// <summary>A pointer to the class name and what it turned out to be.</summary>
    public sealed class MonoClassCandidate
    {
        public long NamePtrAt;            // address holding the pointer to the class name
        public long Klass;                // start of the MonoClass (its element_class points to itself)
        public int Token;                 // metadata TypeDef token (0x02xxxxxx)
        public int VTableSize;
        public string Namespace = "";
        public string Rejected;           // why this is not a class record (null = accepted)
        public bool Il2Cpp;               // IL2CPP Il2CppClass rather than Mono MonoClass
        public long PreferredStatic;      // static-data block that held the active instance last time

        /// <summary>What the first field of an instance holds: Mono -> the vtable, IL2CPP -> the class itself.</summary>
        public long HeaderValue { get { return Il2Cpp ? Klass : VTable; } }

        /// <summary>Enough is known to look for the active instance.</summary>
        public bool Ready { get { return Il2Cpp ? Fields.Count > 0 && StaticCandidates.Count > 0 : VTable != 0 && StaticCandidates.Count > 0; } }

        public long FieldsArray;          // MonoClassField[], 0 until Mono sets the fields up
        public List<MonoField> Fields = new List<MonoField>();
        public long RuntimeInfo;          // MonoClassRuntimeInfo, 0 until the class is used in a domain
        public long VTable;               // MonoVTable for that domain
        public List<long> StaticCandidates = new List<long>();   // possible static-data blocks (validated when Active is set)

        public MonoField Field(string name)
        {
            foreach (var f in Fields) if (f.Name == name) return f;
            return null;
        }

        /// <summary>
        /// The static storage for a property or field: "Active", or the compiler's backing field of an auto-property
        /// ("&lt;Active&gt;k__BackingField"), or any static field whose name contains it.
        /// </summary>
        public MonoField StaticStorage(string name)
        {
            var f = Field(name);
            if (f != null && f.IsStatic && !f.IsLiteral) return f;
            f = Field("<" + name + ">k__BackingField");
            if (f != null && f.IsStatic && !f.IsLiteral) return f;
            foreach (var g in Fields) if (g.IsStatic && !g.IsLiteral && g.Name.Contains(name)) return g;
            return null;
        }
    }

    /// <summary>
    /// Finds a class and its static/instance fields by reading Mono's own runtime structures from another process.
    /// Only layouts that are fixed in Mono's source are relied on:
    ///
    ///   MonoClass            starts with element_class (points to itself for ordinary classes) and contains, in order,
    ///                        MonoImage *image; const char *name; const char *name_space; guint32 type_token; int vtable_size
    ///   MonoClassField       { MonoType *type; const char *name; MonoClass *parent; int offset; }   (0x20 bytes)
    ///   MonoType             attrs in the low 16 bits at +8 (FIELD_ATTRIBUTE_STATIC 0x10, LITERAL 0x40), type code at +10
    ///   MonoClassRuntimeInfo { guint16 max_domain; MonoVTable *domain_vtables[]; }   (array at +8)
    ///   MonoVTable           klass at +0, domain at +0x10, method slots, then the static-data pointer
    ///                        at vtable[vtable_size] (the slot array starts at +0x40 or +0x48 depending on the build)
    ///
    /// Where the fields / runtime-info pointers sit inside MonoClass varies between Mono versions, so they are found by
    /// what they point at, not by offset.
    ///
    /// IL2CPP builds are handled too (Unity's other scripting backend):
    ///   Il2CppClass          { const Il2CppImage *image; void *gc_desc; const char *name; const char *namespaze; ... }
    ///                        and it points to itself several times (element_class, castClass, klass)
    ///   FieldInfo            { const char *name; const Il2CppType *type; Il2CppClass *parent; int32_t offset; ... } (0x20)
    ///   Il2CppObject         starts with the Il2CppClass pointer; static fields live in a block that the class points to
    /// </summary>
    public static class MonoClassReader
    {
        const int ClassBytes = 0x300;                          // how much of the MonoClass is searched for pointers
        static readonly int[] SlotArrayOffsets = { 0x48, 0x40, 0x50, 0x38 };

        [ThreadStatic] static byte[] tlsClass;
        [ThreadStatic] static byte[] tls4;
        [ThreadStatic] static byte[] tlsAscii;
        [ThreadStatic] static StringBuilder tlsSb;

        /// <summary>Every pointer to one of the name strings, checked against the MonoClass layout.</summary>
        public static List<MonoClassCandidate> FindClasses(IProcessMemory mem, List<long> nameStrings, Func<bool> cancelled)
        {
            var list = new List<MonoClassCandidate>();
            foreach (long n in IgtDiscovery.FindWords(mem, new HashSet<long>(nameStrings), true, cancelled))
                list.Add(Inspect(mem, n));
            return list;
        }

        /// <summary>Is the pointer at n the name field of a class record (Mono MonoClass or IL2CPP Il2CppClass)?</summary>
        public static MonoClassCandidate Inspect(IProcessMemory mem, long n)
        {
            var c = InspectMono(mem, n);
            if (c.Rejected == null) return c;

            var i = InspectIl2Cpp(mem, n);
            if (i.Rejected == null) return i;

            c.Rejected = "Mono: " + c.Rejected + "; IL2CPP: " + i.Rejected;
            return c;
        }

        static MonoClassCandidate InspectIl2Cpp(IProcessMemory mem, long n)
        {
            var c = new MonoClassCandidate { NamePtrAt = n, Il2Cpp = true, Klass = n - 0x10 };
            long image = IgtDiscovery.ReadLong(mem, c.Klass);
            long ns = IgtDiscovery.ReadLong(mem, n + 8);
            if (!LooksLikePointer(image)) { c.Rejected = "no image pointer at the start"; return c; }
            if (!LooksLikeAddress(ns)) { c.Rejected = "no namespace pointer after the name"; return c; }

            int selfs = 0;
            for (int off = 0x18; off < 0x100; off += 8)
                if (IgtDiscovery.ReadLong(mem, c.Klass + off) == c.Klass) selfs++;
            if (selfs < 2) { c.Rejected = selfs + " self-pointer(s), expected element_class/castClass/klass"; return c; }

            c.Namespace = ReadAscii(mem, ns, 128) ?? "?";
            return c;
        }

        static MonoClassCandidate InspectMono(IProcessMemory mem, long n)
        {
            var c = new MonoClassCandidate { NamePtrAt = n };
            long image = IgtDiscovery.ReadLong(mem, n - 8);
            long ns = IgtDiscovery.ReadLong(mem, n + 8);
            c.Token = ReadInt(mem, n + 0x10);
            c.VTableSize = ReadInt(mem, n + 0x14);

            if ((c.Token >> 24) != 0x02) { c.Rejected = "type token 0x" + c.Token.ToString("X8") + " is not a TypeDef"; return c; }
            if (c.VTableSize < 0 || c.VTableSize > 4096) { c.Rejected = "vtable_size " + c.VTableSize + " out of range"; return c; }
            if (!LooksLikePointer(image)) { c.Rejected = "no image pointer before the name"; return c; }
            if (!LooksLikeAddress(ns)) { c.Rejected = "no namespace pointer after the name"; return c; }
            c.Namespace = ReadAscii(mem, ns, 128) ?? "?";

            for (int d = 8; d <= 0x100; d += 8)
            {
                if (IgtDiscovery.ReadLong(mem, n - d) == n - d) { c.Klass = n - d; break; }
            }
            if (c.Klass == 0) c.Rejected = "no self-pointing element_class before the name";
            return c;
        }

        /// <summary>
        /// Fills in fields, the vtable and the static-data candidates as far as Mono has created them.
        /// Cheap (reads the class and a few pointers), so it can run often while waiting for a run to start.
        /// </summary>
        public static void Resolve(IProcessMemory mem, MonoClassCandidate c)
        {
            if (c.Klass == 0) return;
            var block = tlsClass ?? (tlsClass = new byte[ClassBytes]);
            int got = mem.Read(c.Klass, block, block.Length);
            got -= got % 8;

            if (c.Fields.Count == 0) FindFields(mem, c, block, got);

            if (c.Il2Cpp)
            {
                // static_fields is one of the class's pointers; which one is confirmed when it holds the active instance
                c.StaticCandidates.Clear();
                for (int i = 0; i < got; i += 8)
                {
                    long p = BitConverter.ToInt64(block, i);
                    if (!LooksLikePointer(p) || p == c.Klass || p == c.FieldsArray) continue;
                    if (!c.StaticCandidates.Contains(p)) c.StaticCandidates.Add(p);
                    if (c.StaticCandidates.Count >= 96) break;
                }
                if (c.PreferredStatic != 0 && !c.StaticCandidates.Contains(c.PreferredStatic)) c.PreferredStatic = 0;
                return;
            }

            if (c.VTable == 0) FindVTable(mem, c, block, got);
            if (c.VTable != 0 && c.StaticCandidates.Count == 0)
            {
                foreach (int slots in SlotArrayOffsets)
                {
                    long s = IgtDiscovery.ReadLong(mem, c.VTable + slots + (long)c.VTableSize * 8);
                    if (LooksLikePointer(s) && !c.StaticCandidates.Contains(s)) c.StaticCandidates.Add(s);
                }
            }
        }

        // the field array: 0x20-byte entries whose parent (+0x10) is this class.
        // Mono MonoClassField { type, name, parent, offset }; IL2CPP FieldInfo { name, type, parent, offset }
        static void FindFields(IProcessMemory mem, MonoClassCandidate c, byte[] block, int got)
        {
            int nameAt = c.Il2Cpp ? 0 : 8, typeAt = c.Il2Cpp ? 8 : 0;
            long bestArr = 0;
            int bestCount = 0;
            for (int i = 0; i < got; i += 8)
            {
                long p = BitConverter.ToInt64(block, i);
                if (!LooksLikePointer(p) || p == c.Klass) continue;
                int count = 0;
                while (count < 1024
                       && IgtDiscovery.ReadLong(mem, p + count * 0x20L + 0x10) == c.Klass
                       && LooksLikeAddress(IgtDiscovery.ReadLong(mem, p + count * 0x20L + nameAt)))   // name: any byte address
                    count++;
                if (count > bestCount) { bestCount = count; bestArr = p; }
            }
            if (bestCount == 0) return;

            c.FieldsArray = bestArr;
            for (int k = 0; k < bestCount; k++)
            {
                long f = bestArr + k * 0x20L;
                long type = IgtDiscovery.ReadLong(mem, f + typeAt);
                int bits = LooksLikePointer(type) ? ReadInt(mem, type + 8) : 0;   // MonoType / Il2CppType: attrs, type code
                int attrs = bits & 0xFFFF;
                c.Fields.Add(new MonoField
                {
                    Name = ReadAscii(mem, IgtDiscovery.ReadLong(mem, f + nameAt), 96) ?? "?",
                    Offset = ReadInt(mem, f + 0x18),
                    IsStatic = (attrs & 0x10) != 0,
                    IsLiteral = (attrs & 0x40) != 0,
                    TypeCode = (bits >> 16) & 0xFF
                });
            }
        }

        // MonoClass.runtime_info: { guint16 max_domain; MonoVTable *domain_vtables[max_domain + 1]; }
        static void FindVTable(IProcessMemory mem, MonoClassCandidate c, byte[] block, int got)
        {
            for (int i = 0; i < got; i += 8)
            {
                long q = BitConverter.ToInt64(block, i);
                if (!LooksLikePointer(q) || q == c.Klass) continue;
                int maxDomain = ReadInt(mem, q) & 0xFFFF;
                if (maxDomain > 64) continue;
                for (int d = 0; d <= maxDomain; d++)
                {
                    long vt = IgtDiscovery.ReadLong(mem, q + 8 + d * 8L);
                    if (!LooksLikePointer(vt) || vt == c.Klass) continue;
                    if (IgtDiscovery.ReadLong(mem, vt) != c.Klass) continue;                   // MonoVTable.klass
                    if (!LooksLikePointer(IgtDiscovery.ReadLong(mem, vt + 0x10))) continue;    // MonoVTable.domain
                    c.RuntimeInfo = q;
                    c.VTable = vt;
                    return;
                }
            }
        }

        /// <summary>
        /// The object stored in the static field at activeOffset, if it is an instance of this class
        /// (its header points at the class's vtable). staticUsed tells which static-data candidate held it.
        /// </summary>
        public static long ActiveInstance(IProcessMemory mem, MonoClassCandidate c, int activeOffset, out long staticUsed)
        {
            staticUsed = 0;
            long header = c.HeaderValue;
            if (header == 0) return 0;

            if (c.PreferredStatic != 0)
            {
                long a = IgtDiscovery.ReadLong(mem, c.PreferredStatic + activeOffset);
                if (a != 0 && LooksLikePointer(a) && IgtDiscovery.ReadLong(mem, a) == header) { staticUsed = c.PreferredStatic; return a; }
            }
            foreach (long s in c.StaticCandidates)
            {
                if (s == c.PreferredStatic) continue;
                long a = IgtDiscovery.ReadLong(mem, s + activeOffset);
                if (a != 0 && LooksLikePointer(a) && IgtDiscovery.ReadLong(mem, a) == header)
                {
                    staticUsed = s;
                    c.PreferredStatic = s;
                    return a;
                }
            }
            return 0;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>A pointer to a structure (8-byte aligned, user-space).</summary>
        public static bool LooksLikePointer(long p)
        {
            return p >= 0x10000 && (p & 7) == 0 && p <= 0x7FFFFFFFFFFFL;
        }

        /// <summary>A pointer to bytes, e.g. a name in the metadata string heap (any alignment).</summary>
        public static bool LooksLikeAddress(long p)
        {
            return p >= 0x10000 && p <= 0x7FFFFFFFFFFFL;
        }

        public static int ReadInt(IProcessMemory mem, long address)
        {
            var b = tls4 ?? (tls4 = new byte[4]);
            return mem.Read(address, b, 4) < 4 ? 0 : BitConverter.ToInt32(b, 0);
        }

        /// <summary>A zero-terminated ASCII identifier/string, or null if it isn't one.</summary>
        public static string ReadAscii(IProcessMemory mem, long address, int max)
        {
            if (!LooksLikeAddress(address) || max <= 0) return null;
            if (tlsAscii == null || tlsAscii.Length < max) tlsAscii = new byte[max];
            var b = tlsAscii;
            int got = mem.Read(address, b, max);
            if (got <= 0) return null;
            var sb = tlsSb ?? (tlsSb = new StringBuilder());
            sb.Clear();
            for (int i = 0; i < got; i++)
            {
                if (b[i] == 0) return sb.ToString();
                if (b[i] < 0x20 || b[i] > 0x7E) return null;
                sb.Append((char)b[i]);
            }
            return null;   // no terminator within max
        }
    }
}
