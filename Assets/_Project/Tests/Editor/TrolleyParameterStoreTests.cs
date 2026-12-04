using IndustrialConveyor.Simulation.Logic;
using NUnit.Framework;
using UnityEngine;

namespace IndustrialConveyor.Tests
{
    public sealed class TrolleyParameterStoreTests
    {
        private const string TestKey = "TrolleyParameters.TestOnly";

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(TestKey);
        }

        [Test]
        public void RememberedParameters_AreCopiedIntoAnotherTrolleyImage()
        {
            var store = new TrolleyParameterStore(TestKey);
            var source = new byte[80];
            source[0] = 7;
            source[79] = 9;
            var target = new byte[80];

            Assert.IsFalse(store.TryLoadRemembered(target), "Nothing remembered yet.");
            store.Remember(source, "T-001");
            source[0] = 99;

            Assert.IsTrue(store.TryLoadRemembered(target));
            Assert.AreEqual(7, target[0], "The remembered set is a copy, later edits of the source do not change it.");
            Assert.AreEqual(9, target[79]);
            Assert.AreEqual("T-001", store.RememberedFrom);
        }

        [Test]
        public void StartupParameters_AreSavedBetweenRunsAndGivenToNewTrolleys()
        {
            var image = new byte[80];
            image[4] = 42;
            new TrolleyParameterStore(TestKey).SaveStartup(image);

            var afterRestart = new TrolleyParameterStore(TestKey);
            Assert.IsFalse(afterRestart.HasStartup, "Not loaded until LoadStartup.");
            afterRestart.LoadStartup();
            var fresh = new byte[80];
            afterRestart.ApplyStartup(fresh);

            Assert.IsTrue(afterRestart.HasStartup);
            Assert.AreEqual(42, fresh[4]);

            afterRestart.ClearStartup();
            var cleared = new TrolleyParameterStore(TestKey);
            cleared.LoadStartup();
            Assert.IsFalse(cleared.HasStartup);
        }
    }
}