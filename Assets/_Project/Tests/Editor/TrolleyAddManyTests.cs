using System;
using IndustrialConveyor.Simulation.Movement;
using IndustrialConveyor.Simulation.TrolleyTypes;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace IndustrialConveyor.Tests
{
    public sealed class TrolleyAddManyTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/TrackTestScene/TrackTestScene.unity";
        private const string TrolleyTypePath = "Assets/_Project/ScriptableObjects/TrolleyTypes/TrolleyType_3m.asset";

        [Test]
        public void AddTrolleysBetweenBarcodes_PlacesEvenlySpacedTrolleysOnTheRequestedBarcodes()
        {
            WithManager(manager =>
            {
                var type = manager.GetTrolleyTypeForLength(3456);
                var before = manager.Trolleys.Count;
                var free = manager.GetSuggestedTrolleyLocation(type);
                var from = manager.GetBarcodeForCenter(type, free);
                var to = from + 24000;
                if (to > 990000)
                {
                    to = from;
                    from = to - 24000;
                }

                var added = manager.AddTrolleysBetweenBarcodes(type, 5, from.ToString(), to.ToString());

                Assert.AreEqual(5, added.Count);
                Assert.AreEqual(before + 5, manager.Trolleys.Count);
                Assert.AreEqual(from, manager.GetBarcode(added[0]), 2);
                Assert.AreEqual(to, manager.GetBarcode(added[4]), 2);
                Assert.AreEqual(6000, manager.GetBarcode(added[1]) - manager.GetBarcode(added[0]), 2);
                Assert.AreEqual(3.456f, added[2].TrolleyType.BodyLengthMeters, 1e-4f);
                Assert.IsFalse(manager.Traffic.TryFindOverlap(manager.Trolleys, out var overlap), overlap);
            });
        }

        [Test]
        public void AddedTrolleys_HaveExactlyOneBodyOfTheTypedLength()
        {
            WithManager(manager =>
            {
                var type = manager.GetTrolleyTypeForLength(3000);
                var free = manager.GetSuggestedTrolleyLocation(type);
                var from = manager.GetBarcodeForCenter(type, free);
                var to = from + 12000;
                if (to > 990000)
                {
                    to = from;
                    from = to - 12000;
                }

                var added = manager.AddTrolleysBetweenBarcodes(type, 3, from.ToString(), to.ToString());

                foreach (var trolley in added)
                {
                    var bodies = 0;
                    foreach (var transform in trolley.Suspension.GetComponentsInChildren<UnityEngine.Transform>(true))
                    {
                        if (!transform.name.EndsWith("_Body"))
                            continue;
                        bodies++;
                        Assert.AreEqual(3f, transform.lossyScale.z, 1e-3f, trolley.TrolleyId + " body length.");
                    }

                    Assert.AreEqual(1, bodies, trolley.TrolleyId + " has exactly one body.");
                }
            });
        }

        [Test]
        public void AddedLiftingTrolley_HasAPlatformAtItsTopLimitAndHangsLowerWhenLowered()
        {
            WithManager(manager =>
            {
                var type = manager.GetTrolleyTypeForLength(3000);
                var location = manager.GetSuggestedTrolleyLocation(type);

                var trolley = manager.AddTrolley(type, location, 4300);

                Assert.IsNotNull(trolley.Lift);
                Assert.AreEqual(4300, trolley.Lift.TopMillimeters);
                Assert.AreEqual(4300f, trolley.Lift.PositionMillimeters);
                Assert.AreEqual(0f, trolley.Suspension.PlatformDropMeters, 1e-6f);

                trolley.Lift.UseHeightProfile = true;
                trolley.Lift.Down(120f);
                for (var step = 0; step < 50; step++)
                    manager.AdvanceSimulation(0.02f);
                Assert.AreEqual(4180f, trolley.Lift.PositionMillimeters, 0.5f);

                manager.ResetSimulation();
                Assert.AreEqual(4300f, trolley.Lift.PositionMillimeters);

                var ordinary = manager.AddTrolley(type, manager.GetSuggestedTrolleyLocation(type));
                Assert.IsNull(ordinary.Lift);
            });
        }

        [Test]
        public void AddTrolleysBetweenBarcodes_AddsLiftingTrolleysWhenATopLimitIsGiven()
        {
            WithManager(manager =>
            {
                var type = manager.GetTrolleyTypeForLength(3000);
                var from = manager.GetBarcodeForCenter(type, manager.GetSuggestedTrolleyLocation(type));
                var to = from + 12000;
                if (to > 990000)
                {
                    to = from;
                    from = to - 12000;
                }

                var added = manager.AddTrolleysBetweenBarcodes(type, 3, from.ToString(), to.ToString(), 2500);

                foreach (var trolley in added)
                    Assert.AreEqual(2500, trolley.Lift.TopMillimeters);
            });
        }

        [Test]
        public void AddTrolleysBetweenBarcodes_AddsNothingWhenTheTrolleysDoNotFitTheRange()
        {
            WithManager(manager =>
            {
                var type = manager.GetTrolleyTypeForLength(3000);
                var before = manager.Trolleys.Count;

                var exception = Assert.Throws<InvalidOperationException>(() =>
                    manager.AddTrolleysBetweenBarcodes(type, 113, "11000", "130000"));

                StringAssert.Contains("need at least 4000 mm", exception.Message);
                Assert.AreEqual(before, manager.Trolleys.Count);
            });
        }

        [Test]
        public void AddTrolleysBetweenBarcodes_PlacesATrolleyFurtherAlongWhenItsPlaceIsTaken()
        {
            WithManager(manager =>
            {
                var type = manager.GetTrolleyTypeForLength(3000);
                var before = manager.Trolleys.Count;
                var occupied = manager.GetBarcode(manager.Trolleys[0]);
                Assume.That(occupied >= 40000 && occupied <= 900000, "The scene trolley must leave room around the range.");
                var from = occupied - 40000;

                // The middle of the five lands on the trolley that is already there.
                var added = manager.AddTrolleysBetweenBarcodes(type, 5, from.ToString(), (from + 80000).ToString(), out var moved);

                Assert.AreEqual(5, added.Count, "The requested number is added.");
                Assert.AreEqual(before + 5, manager.Trolleys.Count);
                Assert.GreaterOrEqual(moved, 1);
                Assert.IsFalse(manager.Traffic.TryFindOverlap(manager.Trolleys, out var overlap), overlap);
                Assert.Greater(manager.GetBarcode(added[2]), occupied, "The trolley that met the other one stands beyond it.");
            });
        }

        private static void WithManager(Action<TrolleySimulationManager> test)
        {
            var previousScenePath = SceneManager.GetActiveScene().path;
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var manager = UnityEngine.Object.FindAnyObjectByType<TrolleySimulationManager>();
                Assert.IsNotNull(manager);
                manager.Initialize();
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<TrolleyTypeDefinition>(TrolleyTypePath));
                test(manager);
            }
            finally
            {
                if (!string.IsNullOrEmpty(previousScenePath) &&
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(previousScenePath) != null)
                    EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
            }
        }
    }
}
