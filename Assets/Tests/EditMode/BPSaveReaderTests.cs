using System;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class BPSaveReaderTests
    {
        // Trimmed from a real decrypted save: slot keys, CRLF/tab layout, and values written straight after the type
        // ("System.Int32"3, "System.Boolean"true, "System.String""text"). Slot 3 is absent, like in the real file.
        static readonly string Sample = (@"{
	""CurrentSave"" : {
		""__type"" : ""ES3PlayMaker.PMDataWrapper,Assembly-CSharp-firstpass"",
		""value"" : {
		""objs"" : {""current save"":{
				""__type"" : ""System.Int32""3
			},""DAY"":{
				""__type"" : ""System.Int32""0
			}
		},
		""arrays"" : {
		},
		""obj"" : null,
		""array"" : null
	}
	},
	""BluePrint"" : {
		""__type"" : ""ES3PlayMaker.PMDataWrapper,Assembly-CSharp-firstpass"",
		""value"" : {
		""objs"" : {""GAME CLOCK"":{
				""__type"" : ""System.Single""0
			},""DAY"":{
				""__type"" : ""System.Int32""4
			},""Dovecote Added"":{
				""__type"" : ""System.Boolean""true
			},""Casino Added"":{
				""__type"" : ""System.Boolean""false
			},""Day String"":{
				""__type"" : ""System.String""""""
			}
		},
		""arrays"" : {
		""RoomRecords Keys"":[
				{
					""__type"" : ""System.String""""TOMB""
				},{
					""__type"" : ""System.String""""HOVEL""
				}],""RoomRecords Values"":[
				{
					""__type"" : ""System.Int32""2
				},{
					""__type"" : ""System.Int32""0
				}]
		},
		""obj"" : null,
		""array"" : null
	}
	},
	""BluePrint2"" : {
		""__type"" : ""ES3PlayMaker.PMDataWrapper,Assembly-CSharp-firstpass"",
		""value"" : {
		""objs"" : {""DAY"":{
				""__type"" : ""System.Int32""9
			}
		},
		""arrays"" : {
		""RoomRecords Keys"":[
				{
					""__type"" : ""System.String""""SHRINE""
				}],""RoomRecords Values"":[
				{
					""__type"" : ""System.Int32""5
				}]
		},
		""obj"" : null,
		""array"" : null
	}
	}
}").Replace("\r\n", "\n").Replace("\n", "\r\n");

        // ---- SlotNumber

        [TestCase("BluePrint", 1)]
        [TestCase("BluePrint2", 2)]
        [TestCase("BluePrint4", 4)]
        [TestCase("BluePrint12", 12)]
        [TestCase("blueprint3", 3)]
        [TestCase("BluePrintX", -1)]
        [TestCase("BluePrint0", -1)]
        [TestCase("Other", -1)]
        [TestCase("", -1)]
        [TestCase(null, -1)]
        public void SlotNumber(string key, int expected)
        {
            Assert.AreEqual(expected, BPSaveReader.SlotNumber(key));
        }

        // ---- Parse

        [Test]
        public void Parse_Reads_Fields_Day_And_Rooms_For_Slot_1()
        {
            var snap = BPSaveReader.Parse(Sample, "BluePrint", DateTime.UtcNow);

            Assert.IsTrue(snap.slotFound);
            Assert.AreEqual("true", snap.fields["Dovecote Added"]);
            Assert.AreEqual("false", snap.fields["Casino Added"]);
            Assert.AreEqual("", snap.fields["Day String"]);               // empty string value
            Assert.AreEqual(4, snap.day);
            Assert.AreEqual(2, snap.rooms["TOMB"]);
            Assert.AreEqual(0, snap.rooms["HOVEL"]);
            CollectionAssert.AreEquivalent(new[] { "BluePrint", "BluePrint2" }, snap.slotsInFile); // "CurrentSave" is not a slot
        }

        [Test]
        public void Parse_Selects_The_Requested_Slot()
        {
            var snap = BPSaveReader.Parse(Sample, "BluePrint2", DateTime.UtcNow);

            Assert.IsTrue(snap.slotFound);
            Assert.AreEqual(9, snap.day);
            Assert.AreEqual(5, snap.rooms["SHRINE"]);
            Assert.IsFalse(snap.fields.ContainsKey("Dovecote Added")); // belongs to slot 1
        }

        [Test]
        public void Parse_Missing_Slot_Is_Empty_Not_An_Error()
        {
            var snap = BPSaveReader.Parse(Sample, "BluePrint3", DateTime.UtcNow);

            Assert.IsFalse(snap.slotFound);
            Assert.AreEqual(0, snap.fields.Count);
            Assert.AreEqual(0, snap.rooms.Count);
        }

        [Test]
        public void Parse_Garbage_Does_Not_Throw()
        {
            var snap = BPSaveReader.Parse("not a save", "BluePrint", DateTime.UtcNow);
            Assert.IsFalse(snap.slotFound);
        }

        // ---- Decrypt (round trip with the documented scheme: salt/IV = first 16 bytes, PBKDF2-SHA1 x100, AES-128-CBC)

        static byte[] Encrypt(string plain, string password)
        {
            var salt = new byte[16];
            new Random(42).NextBytes(salt);

            byte[] key;
            using (var kdf = new Rfc2898DeriveBytes(password, salt, 100)) key = kdf.GetBytes(16);

            using (var aes = Aes.Create())
            {
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;
                aes.IV = salt;
                byte[] data = Encoding.UTF8.GetBytes(plain);
                byte[] cipher;
                using (var enc = aes.CreateEncryptor()) cipher = enc.TransformFinalBlock(data, 0, data.Length);

                var all = new byte[16 + cipher.Length];
                Buffer.BlockCopy(salt, 0, all, 0, 16);
                Buffer.BlockCopy(cipher, 0, all, 16, cipher.Length);
                return all;
            }
        }

        [Test]
        public void Decrypt_RoundTrips()
        {
            byte[] encrypted = Encrypt(Sample, "pw");
            Assert.AreEqual(Sample, BPSaveReader.Decrypt(encrypted, "pw"));
        }

        [Test]
        public void Decrypt_Rejects_Tiny_Input()
        {
            Assert.Throws<System.IO.InvalidDataException>(() => BPSaveReader.Decrypt(new byte[10], "pw"));
        }

        [Test]
        public void Decrypted_Sample_Parses()
        {
            string plain = BPSaveReader.Decrypt(Encrypt(Sample, "pw"), "pw");
            var snap = BPSaveReader.Parse(plain, "BluePrint", DateTime.UtcNow);
            Assert.AreEqual("true", snap.fields["Dovecote Added"]);
        }
    }
}
