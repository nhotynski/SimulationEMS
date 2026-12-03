using IndustrialConveyor.Simulation.Communication;
using NUnit.Framework;

namespace IndustrialConveyor.Tests
{
    public sealed class TrolleyInterfaceLayoutTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void Layout_FillsTheImageWithoutOverlap(bool emsToMaster)
        {
            var block = emsToMaster ? TrolleyInterfaceLayout.EmsToMaster : TrolleyInterfaceLayout.MasterToEms;
            var used = new bool[TrolleyInterfaceLayout.ImageSizeBytes];
            var bitsSeen = new bool[TrolleyInterfaceLayout.ImageSizeBytes, 8];

            foreach (var tag in block.Tags)
            {
                Assert.LessOrEqual(tag.ByteOffset + tag.SizeBytes, TrolleyInterfaceLayout.ImageSizeBytes, tag.Name);
                if (tag.Type == InterfaceTagType.Bool)
                {
                    Assert.IsFalse(bitsSeen[tag.ByteOffset, tag.BitIndex] || used[tag.ByteOffset], tag.Name);
                    bitsSeen[tag.ByteOffset, tag.BitIndex] = true;
                    continue;
                }

                for (var offset = tag.ByteOffset; offset < tag.ByteOffset + tag.SizeBytes; offset++)
                {
                    Assert.IsFalse(used[offset] || HasAnyBit(bitsSeen, offset), tag.Name);
                    used[offset] = true;
                }
            }

            for (var offset = 0; offset < TrolleyInterfaceLayout.ImageSizeBytes; offset++)
                Assert.IsTrue(used[offset] || HasAnyBit(bitsSeen, offset), $"Byte {offset} is not described.");
        }

        [Test]
        public void Tags_DecodeSiemensBigEndianValuesAtTheirAddresses()
        {
            var image = new byte[TrolleyInterfaceLayout.ImageSizeBytes];
            image[0] = 0x3F; image[1] = 0xC0; image[2] = 0x00; image[3] = 0x00;
            image[4] = 0xFF; image[5] = 0xFF; image[6] = 0xFF; image[7] = 0xFE;
            image[40] = 0xFF; image[41] = 0xFE;
            image[46] = 0b0000_0100;

            var tags = TrolleyInterfaceLayout.EmsToMaster.Tags;
            var speed = Find(tags, "R1002_ActValSpeed");
            var position = Find(tags, "I1004_ActPos");
            var packs = Find(tags, "I1179_DataPacksInTotal");
            var auto = Find(tags, "Cabinet_S1251_Auto");

            Assert.AreEqual(1.5f, speed.ReadReal(image));
            Assert.AreEqual("%ID0", speed.GetAddress('I'));
            Assert.AreEqual(-2, position.ReadInteger(image));
            Assert.AreEqual(-2, packs.ReadInteger(image));
            Assert.AreEqual("%IW40", packs.GetAddress('I'));
            Assert.IsTrue(auto.ReadBool(image));
            Assert.AreEqual("%I46.2", auto.GetAddress('I'));
            Assert.AreEqual("%Q46.2", Find(TrolleyInterfaceLayout.MasterToEms.Tags, "C1269_SetModeAct").GetAddress('Q'));
        }

        [Test]
        public void WriteReal_AndWriteDInt_RoundTripBigEndian()
        {
            var image = new byte[TrolleyInterfaceLayout.ImageSizeBytes];
            var speed = TrolleyInterfaceLayout.FindTag(TrolleyInterfaceLayout.EmsToMaster, "R1002_ActValSpeed");
            var position = TrolleyInterfaceLayout.FindTag(TrolleyInterfaceLayout.EmsToMaster, "I1004_ActPos");

            speed.WriteReal(image, 1500.5f);
            position.WriteDInt(image, -1);

            Assert.AreEqual(1500.5f, speed.ReadReal(image));
            Assert.AreEqual(-1, position.ReadInteger(image));
            Assert.AreEqual(0xFF, image[4]);
            Assert.AreEqual(0xFF, image[7]);
            Assert.Throws<System.InvalidOperationException>(() => position.WriteReal(image, 1f));
        }

        private static bool HasAnyBit(bool[,] bits, int offset)
        {
            for (var bit = 0; bit < 8; bit++)
            {
                if (bits[offset, bit])
                    return true;
            }
            return false;
        }

        private static InterfaceTag Find(System.Collections.Generic.IReadOnlyList<InterfaceTag> tags, string name)
        {
            foreach (var tag in tags)
            {
                if (tag.Name == name)
                    return tag;
            }
            Assert.Fail("Missing tag " + name);
            return null;
        }
    }
}
