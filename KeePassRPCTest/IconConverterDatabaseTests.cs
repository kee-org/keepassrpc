using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using KeePassLib;
using KeePassRPC;
using KeePassRPC.JsonRpc;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class IconConverterDatabaseTests
    {
        private static byte[] MakePng(int width, int height, Color colour)
        {
            using (Bitmap bmp = new Bitmap(width, height))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                    g.Clear(colour);

                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        private static string MakePngBase64(int width, int height, Color colour)
        {
            return System.Convert.ToBase64String(MakePng(width, height, colour));
        }

        private static PwCustomIcon AddIcon(PwDatabase db, PwUuid uuid)
        {
            PwCustomIcon icon = new PwCustomIcon(uuid, MakePng(8, 8, Color.Red));
            db.CustomIcons.Add(icon);
            return icon;
        }

        private static KeePassRPC.IconConverter NewConverter()
        {
            // Host-free: the converter only touches the host on the fallback path, which these tests avoid
            return new KeePassRPC.IconConverter(null, null, new string[0]);
        }

        private static ClientMetadata Client(params string[] features)
        {
            return new ClientMetadata { Features = features };
        }

        // ---- FindDatabaseWithCustomIcon ----

        [Test]
        public void FindDatabase_PrefersActiveDatabase()
        {
            var uuid = new PwUuid(true);
            var active = new PwDatabase();
            var other = new PwDatabase();
            AddIcon(active, uuid);
            AddIcon(other, uuid);

            Assert.AreSame(active, KeePassRPC.IconConverter.FindDatabaseWithCustomIcon(active, new[] { other }, uuid));
        }

        [Test]
        public void FindDatabase_FallsBackToOtherOpenDatabase()
        {
            var uuid = new PwUuid(true);
            var active = new PwDatabase();
            var other = new PwDatabase();
            var unrelated = new PwDatabase();
            AddIcon(other, uuid);

            Assert.AreSame(other,
                KeePassRPC.IconConverter.FindDatabaseWithCustomIcon(active, new[] { unrelated, other }, uuid));
        }

        [Test]
        public void FindDatabase_ReturnsNullWhenNoDatabaseHoldsIcon()
        {
            var uuid = new PwUuid(true);
            var active = new PwDatabase();
            var other = new PwDatabase();
            AddIcon(other, new PwUuid(true));

            Assert.IsNull(KeePassRPC.IconConverter.FindDatabaseWithCustomIcon(active, new[] { other }, uuid));
        }

        [Test]
        public void FindDatabase_HandlesNullActiveAndNullList()
        {
            var uuid = new PwUuid(true);
            var other = new PwDatabase();
            AddIcon(other, uuid);

            Assert.AreSame(other, KeePassRPC.IconConverter.FindDatabaseWithCustomIcon(null, new[] { other }, uuid));
            Assert.IsNull(KeePassRPC.IconConverter.FindDatabaseWithCustomIcon(null, null, uuid));
        }

        // ---- IconTargetSize ----

        [Test]
        public void TargetSize_CapsLargerEdgesKeepingSmallerEdge()
        {
            var size = KeePassRPC.IconConverter.IconTargetSize(100, 50, 64);
            Assert.AreEqual(64, size.Width);
            Assert.AreEqual(50, size.Height);
        }

        [Test]
        public void TargetSize_NeverEnlarges()
        {
            var size = KeePassRPC.IconConverter.IconTargetSize(8, 12, 16);
            Assert.AreEqual(8, size.Width);
            Assert.AreEqual(12, size.Height);
        }

        [Test]
        public void TargetSize_ExactlyAtLimitIsUnchanged()
        {
            var size = KeePassRPC.IconConverter.IconTargetSize(64, 64, 64);
            Assert.AreEqual(64, size.Width);
            Assert.AreEqual(64, size.Height);
        }

        // ---- base64ToIcon with an explicit target database ----

        [Test]
        public void NewIcon_GoesIntoTheDatabasePassedIn()
        {
            var converter = NewConverter();
            var dbA = new PwDatabase();
            var dbB = new PwDatabase();
            dbB.UINeedsIconUpdate = false;

            PwUuid uuid = PwUuid.Zero;
            PwIcon iconId = PwIcon.Key;
            bool ok = converter.base64ToIcon(Client(), dbA, MakePngBase64(20, 20, Color.Blue), ref uuid, ref iconId);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, dbA.CustomIcons.Count);
            Assert.AreEqual(0, dbB.CustomIcons.Count);
            Assert.AreEqual(dbA.CustomIcons[0].Uuid, uuid);
            Assert.IsTrue(dbA.UINeedsIconUpdate);
            Assert.IsFalse(dbB.UINeedsIconUpdate);
        }

        [Test]
        public void IdenticalIconAlreadyInTargetDatabase_IsReused()
        {
            var converter = NewConverter();
            var db = new PwDatabase();
            string data = MakePngBase64(20, 20, Color.Green);

            PwUuid first = PwUuid.Zero;
            PwIcon iconId = PwIcon.Key;
            converter.base64ToIcon(Client(), db, data, ref first, ref iconId);

            PwUuid second = PwUuid.Zero;
            converter.base64ToIcon(Client(), db, data, ref second, ref iconId);

            Assert.AreEqual(1, db.CustomIcons.Count);
            Assert.AreEqual(first, second);
        }

        [Test]
        public void IdenticalIconOnlyInOtherDatabase_IsNotReused()
        {
            var converter = NewConverter();
            var dbA = new PwDatabase();
            var dbB = new PwDatabase();
            string data = MakePngBase64(20, 20, Color.Purple);

            // Put the icon into B first, then convert the same image for an entry in A
            PwUuid inB = PwUuid.Zero;
            PwIcon iconId = PwIcon.Key;
            converter.base64ToIcon(Client(), dbB, data, ref inB, ref iconId);

            PwUuid inA = PwUuid.Zero;
            converter.base64ToIcon(Client(), dbA, data, ref inA, ref iconId);

            Assert.AreEqual(1, dbA.CustomIcons.Count);
            Assert.AreEqual(1, dbB.CustomIcons.Count);
            Assert.AreEqual(dbA.CustomIcons[0].Uuid, inA);
            Assert.AreNotEqual(inB, inA);
            Assert.AreEqual(-1, dbA.GetCustomIconIndex(inB));
        }

        [Test]
        public void IconReferenceClient_StoresIconUpTo64Pixels()
        {
            var converter = NewConverter();
            var db = new PwDatabase();

            PwUuid uuid = PwUuid.Zero;
            PwIcon iconId = PwIcon.Key;
            converter.base64ToIcon(Client("KPRPC_FEATURE_ICON_REFERENCES"), db,
                MakePngBase64(100, 100, Color.Orange), ref uuid, ref iconId);

            Assert.AreEqual(1, db.CustomIcons.Count);
            Assert.AreEqual(64, db.CustomIcons[0].GetImage().Width);
            Assert.AreEqual(64, db.CustomIcons[0].GetImage().Height);
        }

        [Test]
        public void InlineClient_StoresIconUpTo16Pixels()
        {
            var converter = NewConverter();
            var db = new PwDatabase();

            PwUuid uuid = PwUuid.Zero;
            PwIcon iconId = PwIcon.Key;
            converter.base64ToIcon(Client(), db, MakePngBase64(100, 100, Color.Orange), ref uuid, ref iconId);

            Assert.AreEqual(16, db.CustomIcons[0].GetImage().Width);
            Assert.AreEqual(16, db.CustomIcons[0].GetImage().Height);
        }
    }
}
