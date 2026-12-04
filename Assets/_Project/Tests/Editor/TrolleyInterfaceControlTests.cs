using IndustrialConveyor.Simulation.Communication;
using IndustrialConveyor.Simulation.Logic;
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
        public void Trolley_DrivesFastThenSlowWithNothingInBetweenAndTheRampScalesWithTheSpeedChange()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 300f, 30000, 40000, slowApproachMm: 3000, rampMs: 500);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var setpoints = new System.Collections.Generic.HashSet<float>();
            var time = 0f;
            var slowSetpointTime = -1f;
            var slowReachedTime = -1f;
            var distanceAtSlowSetpoint = 0f;
            var stopSetpointTime = -1f;
            var stoppedTime = -1f;
            for (var i = 0; i < 2000; i++)
            {
                trolley.Logic.Execute(network);
                var setpoint = trolley.TargetSpeedMetersPerSecond;
                setpoints.Add(Mathf.Round(setpoint * 1000f) / 1000f);
                if (slowSetpointTime < 0f && Mathf.Approximately(setpoint, 0.3f))
                {
                    slowSetpointTime = time;
                    distanceAtSlowSetpoint = (30000 - ReadBarcode(network, trolley)) * 0.001f;
                }
                if (slowSetpointTime >= 0f && stopSetpointTime < 0f && setpoint == 0f)
                    stopSetpointTime = time;

                traffic.Step(trolleys, Step, false);
                time += Step;
                if (slowSetpointTime >= 0f && slowReachedTime < 0f && trolley.ActualSpeedMetersPerSecond <= 0.3f + 1e-3f)
                    slowReachedTime = time;
                if (stopSetpointTime >= 0f && stoppedTime < 0f && trolley.ActualSpeedMetersPerSecond < 1e-3f)
                    stoppedTime = time;
            }

            CollectionAssert.AreEquivalent(new[] { 0f, 0.3f, 1.5f }, setpoints, "Only the fast speed, the slow speed or zero is commanded.");
            Assert.AreEqual(3f, distanceAtSlowSetpoint, 0.15f, "The slow speed starts SlApprDist before the target.");
            Assert.AreEqual(0.5f * 1.2f / 1.5f, slowReachedTime - slowSetpointTime, 0.06f, "1500 to 300 mm/s is 1200 of the 1500 mm/s the ramp refers to.");
            Assert.AreEqual(0.5f * 0.3f / 1.5f, stoppedTime - stopSetpointTime, 0.06f, "300 to 0 mm/s is 300 of the 1500 mm/s the ramp refers to.");
            Assert.AreEqual(30000, ReadBarcode(network, trolley), 150f, "It stops just beyond the target by the ramp's stopping distance.");
            Assert.AreEqual(0f, trolley.ActualSpeedMetersPerSecond, 1e-3f);
            Assert.IsTrue(trolley.Interface.ControlStatus.StartsWith("ARRIVED") || trolley.Interface.ControlStatus.StartsWith("PASSED"),
                trolley.Interface.ControlStatus);
        }

        [Test]
        public void Trolley_PassesTheTargetWithATooLongRampAndDoesNotTurnBack()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 1500f, 30000, 40000, rampMs: 3000);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var slowest = 0f;
            for (var i = 0; i < 1500; i++)
            {
                trolley.Logic.Execute(network);
                traffic.Step(trolleys, Step, false);
                slowest = Mathf.Min(slowest, trolley.ActualSpeedMetersPerSecond);
            }
            var stoppedAt = ReadBarcode(network, trolley);

            for (var i = 0; i < 400; i++)
            {
                trolley.Logic.Execute(network);
                traffic.Step(trolleys, Step, false);
                slowest = Mathf.Min(slowest, trolley.ActualSpeedMetersPerSecond);
            }

            Assert.Greater(stoppedAt, 31500, "The 3 s ramp carries it well beyond the target.");
            Assert.AreEqual(stoppedAt, ReadBarcode(network, trolley), "It stays where it stopped.");
            Assert.AreEqual(0f, slowest, "It never drove backwards.");
            StringAssert.StartsWith("PASSED", trolley.Interface.ControlStatus);
        }

        [Test]
        public void Trolley_DrivesToANewTargetWhenTheDestinationChanges()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 300f, 30000, 50000, slowApproachMm: 1000, rampMs: 100);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            for (var i = 0; i < 1500; i++)
            {
                trolley.Logic.Execute(network);
                traffic.Step(trolleys, Step, false);
            }
            Assert.AreEqual(30000, ReadBarcode(network, trolley), 100f);

            TrolleyInterfaceLayout.FindTag(TrolleyInterfaceLayout.MasterToEms, "I1023_DestPos").WriteDInt(trolley.Interface.MasterToEms, 45000);
            for (var i = 0; i < 1500; i++)
            {
                trolley.Logic.Execute(network);
                traffic.Step(trolleys, Step, false);
            }

            Assert.AreEqual(45000, ReadBarcode(network, trolley), 100f);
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
                trolley.Logic.Execute(network);
                traffic.Step(trolleys, Step, false);
                time += Step;
            }

            Assert.AreEqual(0.5f, time, 0.15f, "0 to MaxSpeed takes the SetRamp time (the type's own acceleration would take 5 s).");
        }

        [Test]
        public void Trolley_UsesTheTrolleyTypesOwnRampWhenSetRampIsZero()
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 300f, 30000, 40000);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var time = 0f;
            while (trolley.ActualSpeedMetersPerSecond < 1.499f && time < 20f)
            {
                trolley.Logic.Execute(network);
                traffic.Step(trolleys, Step, false);
                time += Step;
            }

            Assert.AreEqual(trolley.TrolleyType.MaximumSpeedMetersPerSecond / trolley.TrolleyType.AccelerationMetersPerSecondSquared,
                time, 0.3f);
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
            SetInterface(trolley, 1500f, 200f, 30000, 60000, slowApproachMm: 2000, rampMs: 100);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var slowest = 0f;
            var fastest = 0f;
            var sawReverseStatus = false;
            for (var i = 0; i < 4000; i++)
            {
                trolley.Logic.Execute(network);
                traffic.Step(trolleys, Step, false);
                slowest = Mathf.Min(slowest, trolley.ActualSpeedMetersPerSecond);
                fastest = Mathf.Max(fastest, trolley.ActualSpeedMetersPerSecond);
                sawReverseStatus |= trolley.Interface.ControlStatus.Contains("REVERSE");
            }

            Assert.IsTrue(sawReverseStatus);
            Assert.AreEqual(-1.5f, slowest, 1e-3f, "It drove backwards at the fast speed.");
            Assert.AreEqual(0f, fastest, "It never drove forwards.");
            Assert.AreEqual(30000, ReadBarcode(network, trolley), 60f);
            Assert.AreEqual(0f, trolley.ActualSpeedMetersPerSecond, 1e-3f);
        }
        [TestCase(0)]
        [TestCase(10)]
        [TestCase(100)]
        public void Trolley_StopsWhenItIsWithinTheOkWindowOfTheTarget(int okWindowMm)
        {
            var network = CreateStraightTrack();
            var trolley = CreateTrolley(network.FindEdge("T1"), 5f);
            SetInterface(trolley, 1500f, 300f, 30000, 40000, slowApproachMm: 1000, rampMs: 100);
            var settings = new IndustrialConveyor.Simulation.Logic.TrolleyInternalSettings { OkWindowMillimeters = okWindowMm };
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new[] { trolley };

            var trace = new System.Text.StringBuilder();
            for (var i = 0; i < 1500; i++)
            {
                trolley.Logic.Execute(network, settings);
                traffic.Step(trolleys, Step, false);
                if (i >= 480 && i < 700 && i % 4 == 0)
                    trace.Append($"{ReadBarcode(network, trolley)}@{trolley.ActualSpeedMetersPerSecond:F3}/{trolley.TargetSpeedMetersPerSecond:F3} ");
            }

            var stoppedAt = ReadBarcode(network, trolley);
            UnityEngine.Debug.Log("OKTRACE window=" + okWindowMm + " " + trace);
            Assert.AreEqual(0f, trolley.ActualSpeedMetersPerSecond, 1e-3f);
            Assert.LessOrEqual(stoppedAt, 30000 + 3, "It does not go beyond the target.");
            Assert.GreaterOrEqual(stoppedAt, 30000 - okWindowMm - 3, "It stops at most the window before the target.");
            Assert.AreEqual("ARRIVED", trolley.Interface.ControlStatus);
            if (okWindowMm == 0)
                Assert.GreaterOrEqual(stoppedAt, 30000 - 5, "With no window it stops on the target.");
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
                trolley.Logic.Execute(network);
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

            trolley.Logic.Execute(network);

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
