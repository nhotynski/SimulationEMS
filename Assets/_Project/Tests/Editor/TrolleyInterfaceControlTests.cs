using IndustrialConveyor.Simulation.Communication;
using IndustrialConveyor.Simulation.Movement;
using IndustrialConveyor.Simulation.Suspension;
using IndustrialConveyor.Simulation.Track;
using IndustrialConveyor.Simulation.TrolleyTypes;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace IndustrialConveyor.Tests
{
    public sealed class TrolleyInterfaceControlTests
    {
        private const string TrolleyTypePath = "Assets/_Project/ScriptableObjects/TrolleyTypes/TrolleyType_3m.asset";
        private const float Step = 0.05f;

        private readonly System.Collections.Generic.List<GameObject> trolleyObjects =
            new System.Collections.Generic.List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var trolleyObject in trolleyObjects)
            {
                if (trolleyObject != null)
                    Object.DestroyImmediate(trolleyObject);
            }
            trolleyObjects.Clear();
        }

        [Test]
        public void CalculateTargetSpeed_IsFastFarAwaySlowNearAndZeroOnTheTarget()
        {
            Assert.AreEqual(1.5f, Calculate(50f, 1.5f, 0.2f, 0f, 0f), 1e-4f);
            Assert.AreEqual(0.2f, Calculate(0.06f, 1.5f, 0.2f, 0f, 0f), 0.05f);
            Assert.AreEqual(0f, Calculate(0.005f, 1.5f, 0.2f, 0f, 0f));
            Assert.AreEqual(0f, Calculate(50f, 0f, 0.2f, 0f, 0f));
            Assert.AreEqual(3f, Calculate(500f, 9f, 0.2f, 0f, 0f), 1e-4f);
            Assert.AreEqual(1.5f, Calculate(500f, 1.5f, 9f, 0f, 0f), 1e-4f);
        }

        [Test]
        public void CalculateTargetSpeed_IsSlowWithinTheSlowApproachDistanceAndBrakesOverTheRampBeforeIt()
        {
            // Fast 1.5, slow 0.3, ramp 1.5 s: braking at 0.8 m/s^2 covers 1.35 m, so it starts 4.35 m before the target.
            Assert.AreEqual(1.5f, Calculate(4.4f, 1.5f, 0.3f, 3f, 1.5f), 0.02f);
            Assert.AreEqual(0.3f, Calculate(3f, 1.5f, 0.3f, 3f, 1.5f), 1e-4f);
            Assert.AreEqual(0.3f, Calculate(1f, 1.5f, 0.3f, 3f, 1.5f), 1e-4f);
            var halfway = Calculate(3.675f, 1.5f, 0.3f, 3f, 1.5f, out var rampDeceleration);
            Assert.Greater(halfway, 0.3f);
            Assert.Less(halfway, 1.5f);
            Assert.AreEqual(0.8f, rampDeceleration, 1e-4f);
        }

        [Test]
        public void Trolley_DrivesToTheDestinationBarcodeAndStopsThereWithinTheSpeedLimits()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 200f, 30000, 40000);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var fastest = 0f;
            for (var i = 0; i < 4000; i++)
            {
                TrolleyInterfaceController.Apply(trolley, network);
                traffic.Step(trolleys, Step, false);
                fastest = Mathf.Max(fastest, trolley.ActualSpeedMetersPerSecond);
            }

            Assert.AreEqual(30000, ReadBarcode(network, trolley), 25f, "The reader stopped on the destination barcode.");
            Assert.AreEqual(0f, trolley.ActualSpeedMetersPerSecond, 1e-3f);
            Assert.LessOrEqual(fastest, 1.5f + 1e-3f, "Never faster than R1201_MaxSpeed.");
            Assert.AreEqual("ARRIVED", trolley.Interface.ControlStatus);
        }

        [Test]
        public void Trolley_BrakesOverTheRampAndIsSlowFromTheSlowApproachDistance()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 300f, 30000, 40000, slowApproachMm: 3000, rampMs: 1500);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var time = 0f;
            var reachedFast = false;
            var brakingStart = -1f;
            var slowReached = -1f;
            var distanceWhenSlow = 0f;
            for (var i = 0; i < 4000; i++)
            {
                TrolleyInterfaceController.Apply(trolley, network);
                traffic.Step(trolleys, Step, false);
                time += Step;
                var speed = trolley.ActualSpeedMetersPerSecond;
                reachedFast |= speed >= 1.499f;
                if (reachedFast && brakingStart < 0f && speed < 1.5f - 0.01f)
                    brakingStart = time;
                if (brakingStart >= 0f && slowReached < 0f && speed <= 0.3f + 0.02f)
                {
                    slowReached = time;
                    distanceWhenSlow = (30000 - ReadBarcode(network, trolley)) * 0.001f;
                }
            }

            Assert.Greater(brakingStart, 0f, "The trolley reached the fast speed and then braked.");
            Assert.AreEqual(1.5f, slowReached - brakingStart, 0.3f, "Fast to slow takes the SetRamp time.");
            Assert.AreEqual(3f, distanceWhenSlow, 0.3f, "The slow speed is reached at SlApprDist before the target.");
            Assert.AreEqual(30000, ReadBarcode(network, trolley), 25f);
        }

        [Test]
        public void Trolley_AcceleratesToTheFastSpeedWithinTheRampTime()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 300f, 30000, 40000, rampMs: 500);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var time = 0f;
            while (trolley.ActualSpeedMetersPerSecond < 1.499f && time < 10f)
            {
                TrolleyInterfaceController.Apply(trolley, network);
                traffic.Step(trolleys, Step, false);
                time += Step;
            }

            Assert.AreEqual(0.5f, time, 0.15f, "0 to MaxSpeed takes the SetRamp time (the type's own acceleration would take 5 s).");
        }

        [Test]
        public void Trolley_ReversesWithANegativeTargetSpeedAndStopsAtTheStartOfTheTrack()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            trolley.TargetSpeedMetersPerSecond = -1f;
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var slowest = 0f;
            for (var i = 0; i < 400; i++)
            {
                traffic.Step(trolleys, Step, false);
                slowest = Mathf.Min(slowest, trolley.ActualSpeedMetersPerSecond);
            }

            Assert.AreEqual(-1f, slowest, 1e-3f, "Reversed at the commanded speed.");
            Assert.AreEqual(0f, trolley.ActualSpeedMetersPerSecond, 1e-3f);
            Assert.AreEqual(trolley.TrolleyType.BodyLengthMeters * 0.5f, trolley.SimulationPositionMeters, 0.15f,
                "Stopped with its rear end at the free start of the track, like a forward stop at a dead end.");
        }

        [Test]
        public void Trolley_ReversingKeepsTheMinimumGapToTheTrolleyBehind()
        {
            var network = CreateStraightTrack();
            var rear = CreateTrolley(network.FindEdge("T1"), 20f);
            var front = CreateTrolley(network.FindEdge("T1"), 30f);
            rear.TargetSpeedMetersPerSecond = 0f;
            front.TargetSpeedMetersPerSecond = -1f;
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { rear, front };

            for (var i = 0; i < 600; i++)
            {
                traffic.Step(trolleys, Step, false);
                Assert.IsFalse(traffic.TryFindOverlap(trolleys, out var overlap), overlap);
            }

            var required = (rear.TrolleyType.BodyLengthMeters + front.TrolleyType.BodyLengthMeters) * 0.5f + 1f;
            Assert.AreEqual(required, front.SimulationPositionMeters - rear.SimulationPositionMeters, 0.3f);
            Assert.AreEqual(0f, front.ActualSpeedMetersPerSecond, 1e-3f);
        }

        [Test]
        public void Trolley_ReversesFromALiftPlatformBackOntoTheEntryTrack()
        {
            var network = TrackFileReaderTests.ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "20000" },
                new[] { "EMS_TrackLift", "E1", "T1", "Q0", "I0", "4000", "", "", "", "", "", "4000", "", "", "-4000" },
                new[] { "EMS_Track", "T2", "E1", "Q0", "I0", "40000" }
            });
            var lift = network.FindNode("E1");
            lift.ForceOutIndex(1);
            var trolley = CreateTrolley(lift.OutEdges[1], 2f);
            trolley.TargetSpeedMetersPerSecond = -1f;
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            for (var i = 0; i < 200; i++)
                traffic.Step(trolleys, Step, false);

            Assert.AreSame(network.FindEdge("T1"), trolley.Edge, "Reversed off the platform onto the entry track.");
            Assert.Less(trolley.SimulationPositionMeters, network.FindEdge("T1").LengthMeters);
        }

        [Test]
        public void Trolley_DrivesBackwardsToADestinationBehindIt()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 40f);
            SetInterface(trolley, 1500f, 200f, 30000, 60000, slowApproachMm: 2000);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var slowest = 0f;
            var sawReverseStatus = false;
            for (var i = 0; i < 4000; i++)
            {
                TrolleyInterfaceController.Apply(trolley, network);
                traffic.Step(trolleys, Step, false);
                slowest = Mathf.Min(slowest, trolley.ActualSpeedMetersPerSecond);
                sawReverseStatus |= trolley.Interface.ControlStatus.Contains("REVERSE");
            }

            Assert.IsTrue(sawReverseStatus);
            Assert.Less(slowest, -1f, "It drove backwards at the fast speed.");
            Assert.GreaterOrEqual(slowest, -1.5f - 1e-3f);
            Assert.AreEqual(30000, ReadBarcode(network, trolley), 25f);
            Assert.AreEqual(0f, trolley.ActualSpeedMetersPerSecond, 1e-3f);
            Assert.AreEqual("ARRIVED", trolley.Interface.ControlStatus);
        }

        [Test]
        public void Trolley_DoesNotMoveWhileTheForwardLimitIsBelowTheDestination()
        {
            AssertHeld(30000, 29999, 0, "HOLD: LimSwSWFwd < DestPos");
        }

        [Test]
        public void Trolley_DoesNotMoveWhileTheReverseLimitIsAboveTheDestination()
        {
            AssertHeld(30000, 40000, 30001, "HOLD: LimSwSWRev > DestPos");
        }

        private void AssertHeld(int destination, int forwardLimit, int reverseLimit, string expectedStatus)
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 200f, destination, forwardLimit, reverseLimit);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            for (var i = 0; i < 400; i++)
            {
                TrolleyInterfaceController.Apply(trolley, network);
                traffic.Step(trolleys, Step, false);
            }

            Assert.AreEqual(5f, trolley.SimulationPositionMeters, 1e-3f);
            Assert.AreEqual(0f, trolley.ActualSpeedMetersPerSecond, 1e-4f);
            Assert.AreEqual(expectedStatus, trolley.Interface.ControlStatus);
        }


        [Test]
        public void Trolley_IsLeftAloneWhileInterfaceControlIsOff()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);

            TrolleyInterfaceController.Apply(trolley, network);

            Assert.AreEqual(1.5f, trolley.TargetSpeedMetersPerSecond);
            Assert.AreEqual("OFF", trolley.Interface.ControlStatus);
        }

        private static TrackNetwork CreateStraightTrack()
        {
            return TrackFileReaderTests.ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "60000" }
            });
        }

        private static float Calculate(float distance, float fast, float slow, float slowApproach, float rampSeconds)
        {
            return Calculate(distance, fast, slow, slowApproach, rampSeconds, out _);
        }

        private static float Calculate(float distance, float fast, float slow, float slowApproach, float rampSeconds,
            out float rampDeceleration)
        {
            return TrolleyInterfaceController.CalculateTargetSpeed(distance, fast, slow, slowApproach, rampSeconds, 0.5f, 3f,
                out rampDeceleration);
        }

        private static void SetInterface(TrolleyData trolley, float fastMmPerSecond, float slowMmPerSecond, int destination,
            int forwardLimit, int reverseLimit = 0, int slowApproachMm = 0, int rampMs = 0)
        {
            var image = trolley.Interface.MasterToEms;
            var block = TrolleyInterfaceLayout.MasterToEms;
            TrolleyInterfaceLayout.FindTag(block, "R1201_MaxSpeed").WriteReal(image, fastMmPerSecond);
            TrolleyInterfaceLayout.FindTag(block, "R1200_MinSpeed").WriteReal(image, slowMmPerSecond);
            TrolleyInterfaceLayout.FindTag(block, "I1023_DestPos").WriteDInt(image, destination);
            TrolleyInterfaceLayout.FindTag(block, "I1257_LimSwSWFwd").WriteDInt(image, forwardLimit);
            TrolleyInterfaceLayout.FindTag(block, "I1258_LimSwSWRev").WriteDInt(image, reverseLimit);
            TrolleyInterfaceLayout.FindTag(block, "I1204_SlApprDist").WriteDInt(image, slowApproachMm);
            TrolleyInterfaceLayout.FindTag(block, "I1013_SetRamp").WriteDInt(image, rampMs);
            trolley.Interface.ControlEnabled = true;
        }

        private static int ReadBarcode(TrackNetwork network, TrolleyData trolley)
        {
            var reader = network.ResolveOffset(trolley.Edge, trolley.SimulationPositionMeters,
                trolley.TrolleyType.BarcodeReaderMountingPositionMeters.z, trolley.Trail);
            return network.GetBarcode(reader);
        }

        private TrolleyData CreateTrolley(TrackEdge edge, float meters)
        {
            var type = AssetDatabase.LoadAssetAtPath<TrolleyTypeDefinition>(TrolleyTypePath);
            Assert.IsNotNull(type, TrolleyTypePath);
            var trolleyObject = new GameObject("Interface control test trolley");
            trolleyObjects.Add(trolleyObject);
            var suspension = trolleyObject.AddComponent<TrolleySuspension>();
            var serialized = new SerializedObject(suspension);
            serialized.FindProperty("trolleyType").objectReferenceValue = type;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return new TrolleyData("T-001", suspension, edge, meters, 1.5f);
        }
    }
}
