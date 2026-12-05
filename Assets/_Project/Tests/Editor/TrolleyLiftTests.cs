using IndustrialConveyor.Simulation.Logic;
using NUnit.Framework;

namespace IndustrialConveyor.Tests
{
    public sealed class TrolleyLiftTests
    {
        private static TrolleyLift CreateActiveLift(int top)
        {
            return new TrolleyLift(top) { UseHeightProfile = true };
        }

        [Test]
        public void NewLift_StandsAtItsTopLimitAndDoesNotFollowTheProfile()
        {
            var lift = new TrolleyLift(4300);

            Assert.AreEqual(4300f, lift.PositionMillimeters);
            Assert.AreEqual(0f, lift.DropMeters, 1e-6f);
            Assert.IsFalse(lift.IsMoving);
            Assert.IsFalse(lift.UseHeightProfile);
        }

        [Test]
        public void Down_LowersThePlatformAtTheGivenSpeedAndStopsAtTheBottom()
        {
            var lift = CreateActiveLift(4300);
            var profile = new LiftHeightProfile();

            lift.Down(profile.ManualSpeedMillimetersPerSecond);
            lift.Update(-1, 1f, profile);
            Assert.AreEqual(4180f, lift.PositionMillimeters, 1e-3f, "120 mm/s for one second.");
            Assert.AreEqual(0.12f, lift.DropMeters, 1e-5f);

            lift.Update(-1, 100f, profile);
            Assert.AreEqual(0f, lift.PositionMillimeters, "Stops at the bottom.");
            Assert.IsFalse(lift.IsMoving);
        }

        [Test]
        public void Stop_HoldsThePlatformAndUpReturnsToTheTop()
        {
            var lift = CreateActiveLift(1000);
            var profile = new LiftHeightProfile();

            lift.Down(500);
            lift.Update(-1, 0.5f, profile);
            lift.Stop();
            lift.Update(-1, 5f, profile);
            Assert.AreEqual(750f, lift.PositionMillimeters, 1e-3f);

            lift.Up(500);
            lift.Update(-1, 10f, profile);
            Assert.AreEqual(1000f, lift.PositionMillimeters, "Never above the top limit.");
        }

        [Test]
        public void MoveTo_LimitsTheTargetToTheRange()
        {
            var lift = CreateActiveLift(2000);

            lift.MoveTo(9000f, 100f);
            Assert.AreEqual(2000f, lift.TargetMillimeters);
            lift.MoveTo(-5f, 100f);
            Assert.AreEqual(0f, lift.TargetMillimeters);
        }

        [Test]
        public void Row_StartsWhenTheBarcodeIsPassedInEitherDirection()
        {
            var lift = CreateActiveLift(4300);
            var profile = new LiftHeightProfile();
            profile.Steps[0].Barcode = 20000;
            profile.Steps[0].HeightMillimeters = 1000;
            profile.Steps[0].SpeedMillimetersPerSecond = 300;
            profile.Steps[1].Barcode = 30000;
            profile.Steps[1].HeightMillimeters = 4300;
            profile.Steps[1].SpeedMillimetersPerSecond = 200;

            lift.Update(19900, 0f, profile);
            lift.Update(19980, 0f, profile);
            Assert.IsFalse(lift.IsMoving, "Not reached yet.");

            lift.Update(20030, 0f, profile);
            Assert.AreEqual(1000f, lift.TargetMillimeters);
            Assert.AreEqual(300f, lift.SpeedMillimetersPerSecond);

            lift.Update(20030, 100f, profile);
            Assert.AreEqual(1000f, lift.PositionMillimeters);

            lift.Update(29950, 0f, profile);
            lift.Update(30000, 0f, profile);
            Assert.AreEqual(4300f, lift.TargetMillimeters, "Landing exactly on the barcode counts as passing it.");

            // Driving back over row 1 triggers it as well.
            lift.Update(20040, 0f, profile);
            lift.Update(19990, 0f, profile);
            Assert.AreEqual(1000f, lift.TargetMillimeters);
        }

        [Test]
        public void Row_IsNotStartedByABarcodeJump()
        {
            var lift = CreateActiveLift(4300);
            var profile = new LiftHeightProfile();
            profile.Steps[0].Barcode = 50000;
            profile.Steps[0].HeightMillimeters = 0;

            lift.Update(10000, 0f, profile);
            lift.Update(90000, 0f, profile);
            Assert.AreEqual(4300f, lift.TargetMillimeters, "A jump (the trolley was moved) is not driving past the barcode.");

            lift.Update(-1, 0f, profile);
            lift.Update(49900, 0f, profile);
            lift.Update(50100, 0f, profile);
            Assert.AreEqual(0f, lift.TargetMillimeters, "A normal pass starts the row.");

            lift.Reset();
            Assert.AreEqual(4300f, lift.PositionMillimeters);
            Assert.AreEqual(4300f, lift.TargetMillimeters);
        }

        [Test]
        public void WithoutTheHeightProfileThePlatformIsNeverLoweredAndReturnsToTheTop()
        {
            var lift = new TrolleyLift(4300);
            var profile = new LiftHeightProfile();
            profile.Steps[0].Barcode = 20000;
            profile.Steps[0].HeightMillimeters = 0;

            lift.Update(19900, 0f, profile);
            lift.Update(20100, 1f, profile);
            Assert.AreEqual(4300f, lift.PositionMillimeters, "The row is ignored.");

            lift.UseHeightProfile = true;
            lift.Down(1000);
            lift.Update(20100, 1f, profile);
            Assert.AreEqual(3300f, lift.PositionMillimeters, 1e-3f);

            lift.UseHeightProfile = false;
            lift.Update(20100, 10f, profile);
            Assert.AreEqual(4300f, lift.PositionMillimeters, "Switching the profile off raises the platform back to the top.");
        }

        [Test]
        public void HeightProfile_IsSavedAndLoadedBack()
        {
            const string key = "LiftHeightProfile.TestOnly";
            UnityEngine.PlayerPrefs.DeleteKey(key);
            try
            {
                var saved = new LiftHeightProfile(key);
                Assert.IsFalse(saved.HasSaved);
                Assert.IsFalse(saved.Load(), "Nothing saved yet.");

                saved.ManualSpeedMillimetersPerSecond = 250;
                saved.Steps[0].Barcode = 65000;
                saved.Steps[0].HeightMillimeters = 300;
                saved.Steps[0].SpeedMillimetersPerSecond = 90;
                saved.Steps[9].Barcode = 110000;
                saved.Steps[9].HeightMillimeters = 4000;
                saved.Save();

                var loaded = new LiftHeightProfile(key);
                Assert.IsTrue(loaded.HasSaved);
                Assert.IsTrue(loaded.Load());
                Assert.AreEqual(250, loaded.ManualSpeedMillimetersPerSecond);
                Assert.AreEqual(65000, loaded.Steps[0].Barcode);
                Assert.AreEqual(300, loaded.Steps[0].HeightMillimeters);
                Assert.AreEqual(90, loaded.Steps[0].SpeedMillimetersPerSecond);
                Assert.IsFalse(loaded.Steps[1].IsActive);
                Assert.AreEqual(110000, loaded.Steps[9].Barcode);

                UnityEngine.PlayerPrefs.SetString(key, "broken");
                Assert.IsFalse(loaded.Load(), "A damaged save is rejected.");
                Assert.AreEqual(250, loaded.ManualSpeedMillimetersPerSecond, "and changes nothing.");

                loaded.ClearSaved();
                Assert.IsFalse(loaded.HasSaved);
            }
            finally
            {
                UnityEngine.PlayerPrefs.DeleteKey(key);
            }
        }

        [Test]
        public void TheHeightProfileIsSharedByAllLifts()
        {
            var first = CreateActiveLift(4300);
            var second = CreateActiveLift(2000);
            var profile = new LiftHeightProfile();
            profile.Steps[0].Barcode = 1000;
            profile.Steps[0].HeightMillimeters = 500;

            foreach (var lift in new[] { first, second })
            {
                lift.Update(900, 0f, profile);
                lift.Update(1100, 0f, profile);
                Assert.AreEqual(500f, lift.TargetMillimeters);
            }
        }
    }
}
