using IndustrialConveyor.Simulation.Movement;
using IndustrialConveyor.Simulation.Suspension;
using IndustrialConveyor.Simulation.Track;
using IndustrialConveyor.Simulation.TrolleyTypes;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace IndustrialConveyor.Tests
{
    public sealed class LiftCarryTests
    {
        private const string TrolleyTypePath = "Assets/_Project/ScriptableObjects/TrolleyTypes/TrolleyType_3m.asset";
        private const float Step = 0.1f;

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
        public void KiaDoorWorkbook_TrolleysTravelThroughAllLiftsWithoutOverlap()
        {
            var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "szyna_kia_door.xlsm"));
            if (!System.IO.File.Exists(path))
                Assert.Ignore("szyna_kia_door.xlsm is not in the project folder.");

            var network = TrackFileReader.Read(path);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolleys = new TrolleyData[3];
            for (var i = 0; i < trolleys.Length; i++)
            {
                var location = network.ResolveMainRoute(5f + i * 12f);
                trolleys[i] = CreateTrolley(location.Edge, location.Meters, "T-00" + (i + 1));
            }

            var lifts = new System.Collections.Generic.List<TrackNode>();
            foreach (var node in network.Nodes)
            {
                if (node.IsCarryLift)
                    lifts.Add(node);
            }
            Assert.AreEqual(6, lifts.Count);

            var liftedByTrolleys = 0;
            var reachedUpperTrackAfterFirstLift = false;
            for (var step = 0; step < 12000; step++)
            {
                foreach (var lift in lifts)
                    Operate(lift, trolleys);
                var wasMoving = CountMoving(lifts);
                traffic.Step(trolleys, Step, false);
                if (CountMoving(lifts) < wasMoving)
                    liftedByTrolleys++;
                foreach (var trolley in trolleys)
                    reachedUpperTrackAfterFirstLift |= trolley.Edge.Name == "T22_1";
                if (step % 50 == 0)
                {
                    Assert.IsFalse(traffic.TryFindOverlap(trolleys, out var overlap), overlap);
                    foreach (var trolley in trolleys)
                        Assert.That(trolley.VerticalOffsetMeters, Is.InRange(-4.001f, 4.001f));
                }
            }

            Assert.Greater(liftedByTrolleys, 0, "The lifts moved.");
            Assert.IsTrue(reachedUpperTrackAfterFirstLift, "A trolley was carried down at E20, rode T21 and was lifted back up at E22.");
        }

        // A simple operator: raise a lift to the entry level for a waiting trolley, lower it once one stands aboard.
        private static void Operate(TrackNode lift, TrolleyData[] trolleys)
        {
            if (lift.IsLiftMoving)
                return;
            if (lift.SelectedOutIndex == lift.CarryEntryPosition)
            {
                foreach (var trolley in trolleys)
                {
                    if (trolley.Edge == lift.OutEdges[lift.CarryEntryPosition] && trolley.ActualSpeedMetersPerSecond < 0.05f &&
                        trolley.SimulationPositionMeters > 1.4f)
                        lift.RequestOutIndex(lift.CarryExitPosition);
                }
                return;
            }

            foreach (var trolley in trolleys)
            {
                var entryEdge = lift.InEdges[0];
                if (trolley.Edge == entryEdge && entryEdge.LengthMeters - trolley.SimulationPositionMeters < 6f)
                    lift.RequestOutIndex(lift.CarryEntryPosition);
            }
        }

        private static int CountMoving(System.Collections.Generic.List<TrackNode> lifts)
        {
            var count = 0;
            foreach (var lift in lifts)
            {
                if (lift.IsLiftMoving)
                    count++;
            }
            return count;
        }

        [Test]
        public void Lift_CarriesAStoppedTrolleyDownToTheLowerTrack()
        {
            var network = TrackFileReaderTests.ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "20000" },
                new[] { "EMS_TrackLift", "E1", "T1", "Q0", "I0", "4000", "", "", "", "", "", "4000", "", "", "-4000" },
                new[] { "EMS_Track", "T2", "E1", "Q0", "I0", "40000" }
            });
            var lift = network.FindNode("E1");
            var traffic = new TrolleyTraffic(network, 1f);
            var trolley = CreateTrolley(network.FindEdge("T1"), 12f);
            var trolleys = new[] { trolley };

            lift.RequestOutIndex(1);
            RunUntil(traffic, trolleys, () => trolley.Edge == lift.OutEdges[1] && trolley.ActualSpeedMetersPerSecond < 0.01f &&
                                              trolley.SimulationPositionMeters > 2f);
            Assert.AreEqual(1, lift.SelectedOutIndex, "The lift rose to the level of T1.");
            Assert.AreEqual(0f, lift.LiftHeightMeters, 0.001f);
            Assert.IsFalse(trolley.IsCarried);

            lift.RequestOutIndex(0);
            var lowestOffset = 0f;
            var guard = 0;
            while (lift.SelectedOutIndex != 0 && guard++ < 200)
            {
                traffic.Step(trolleys, Step, false);
                lowestOffset = Mathf.Min(lowestOffset, trolley.VerticalOffsetMeters);
                if (lift.IsLiftMoving)
                    Assert.IsTrue(trolley.IsCarried, "The trolley rides the moving platform.");
            }

            Assert.AreEqual(0, lift.SelectedOutIndex, "The lift went down with the trolley.");
            Assert.Less(lowestOffset, -1f, "The trolley was lowered together with the platform.");
            Assert.AreSame(lift.OutEdges[0], trolley.Edge, "The trolley is now on the lower track.");
            Assert.AreEqual(0f, trolley.VerticalOffsetMeters, 0.001f);
            Assert.IsFalse(trolley.IsCarried);

            RunUntil(traffic, trolleys, () => trolley.SimulationPositionMeters > 12f);
            Assert.AreSame(network.FindEdge("T2"), trolley.Edge);
            Assert.AreEqual(-4f, trolley.Edge.SampleAt(trolley.SimulationPositionMeters).Position.y, 0.001f);
        }

        [Test]
        public void Lift_DoesNotStartWhileATrolleyIsStillDrivingOntoThePlatform()
        {
            var network = TrackFileReaderTests.ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "20000" },
                new[] { "EMS_TrackLift", "E1", "T1", "Q0", "I0", "4000", "", "", "", "", "", "4000", "", "", "-4000" },
                new[] { "EMS_Track", "T2", "E1", "Q0", "I0", "40000" }
            });
            var lift = network.FindNode("E1");
            lift.ForceOutIndex(1);
            var traffic = new TrolleyTraffic(network, 1f);
            var trolley = CreateTrolley(network.FindEdge("T1"), 14f);
            var trolleys = new[] { trolley };

            for (var i = 0; i < 200 && trolley.Edge != lift.OutEdges[1]; i++)
                traffic.Step(trolleys, Step, false);
            Assert.AreSame(lift.OutEdges[1], trolley.Edge, "The trolley boarded the raised platform.");

            lift.RequestOutIndex(0);
            traffic.Step(trolleys, Step, false);
            Assert.IsFalse(lift.IsLiftMoving, "A trolley that has not yet stopped on the platform keeps the lift where it is.");
        }

        [Test]
        public void Switch_MovesForHalfASecondAndPassesNobodyWhileMoving()
        {
            var network = TrackFileReaderTests.ReadLayout(SplitLayout);
            var node = network.FindNode("S2");
            var t1 = network.FindEdge("T1");
            var traffic = new TrolleyTraffic(network, 1f);
            var trolley = CreateTrolley(t1, 5f);
            trolley.TargetSpeedMetersPerSecond = 0f;
            var trolleys = new[] { trolley };
            Assert.AreEqual(1, node.SelectedOutIndex);

            node.RequestOutIndex(0);
            var steps = 0;
            var closedWhileMoving = true;
            while ((steps == 0 || node.IsSwitchMoving) && steps < 30)
            {
                traffic.Step(trolleys, Step, false);
                steps++;
                if (node.IsSwitchMoving)
                    closedWhileMoving &= network.NextEdge(t1) == null && node.IsLocked;
            }

            Assert.IsTrue(closedWhileMoving, "A moving switch is locked and connects nothing.");
            Assert.That(steps, Is.InRange(5, 7), "The move takes " + TrackNode.SwitchMoveSeconds + " s.");
            Assert.AreEqual(0, node.SelectedOutIndex);
            Assert.IsFalse(node.IsLocked);
            Assert.AreSame(network.FindEdge("TL"), network.NextEdge(t1));
        }

        [Test]
        public void Switch_WaitsWhileATrolleyStandsOnIt()
        {
            var network = TrackFileReaderTests.ReadLayout(SplitLayout);
            var node = network.FindNode("S2");
            var traffic = new TrolleyTraffic(network, 1f);
            var t1 = network.FindEdge("T1");
            var trolley = CreateTrolley(t1, t1.LengthMeters - 1f);
            trolley.TargetSpeedMetersPerSecond = 0f;
            var trolleys = new[] { trolley };

            node.RequestOutIndex(0);
            for (var i = 0; i < 10; i++)
                traffic.Step(trolleys, Step, false);

            Assert.IsFalse(node.IsSwitchMoving);
            Assert.IsTrue(node.IsLocked);
            Assert.AreEqual(1, node.SelectedOutIndex, "The switch keeps its position while a trolley is on it.");
        }

        private static readonly string[][] SplitLayout =
        {
            new[] { "EMS_Track", "T1", "", "", "", "50000" },
            new[] { "EMS_Switch2WayOut", "S2", "T1", "Q0", "I0", "", "30 30", "3000 3000", "0 0", "0 0" },
            new[] { "EMS_Track", "TL", "S2", "Q0", "I0", "6000" },
            new[] { "EMS_Track", "TR", "S2", "Q1", "I0", "6000" }
        };

        private static void RunUntil(TrolleyTraffic traffic, TrolleyData[] trolleys, System.Func<bool> done)
        {
            var guard = 0;
            while (!done() && guard++ < 1500)
                traffic.Step(trolleys, Step, false);
            Assert.IsTrue(done(), "The scenario did not finish within the time limit.");
        }

        private TrolleyData CreateTrolley(TrackEdge edge, float meters, string id = "T-001")
        {
            var type = AssetDatabase.LoadAssetAtPath<TrolleyTypeDefinition>(TrolleyTypePath);
            Assert.IsNotNull(type, TrolleyTypePath);
            var trolleyObject = new GameObject("Lift test trolley " + id);
            trolleyObjects.Add(trolleyObject);
            var suspension = trolleyObject.AddComponent<TrolleySuspension>();
            var serialized = new SerializedObject(suspension);
            serialized.FindProperty("trolleyType").objectReferenceValue = type;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return new TrolleyData(id, suspension, edge, meters, 1.5f);
        }
    }
}
