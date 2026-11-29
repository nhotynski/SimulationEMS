using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using IndustrialConveyor.Simulation.Track;
using NUnit.Framework;

namespace IndustrialConveyor.Tests
{
    public sealed class TrackFileReaderTests
    {
        private static readonly string[][] ClosedRectangleSegments =
        {
            new[] { "Label", "Type", "Length_m", "Direction", "Angle_deg", "Radius_m" },
            new[] { "North", "Straight", "20", "", "", "" },
            new[] { "C1", "Curve", "", "Right", "90", "5" },
            new[] { "East", "Straight", "10,5", "", "", "" },
            new[] { "C2", "Curve", "", "Right", "90", "5" },
            new[] { "South", "Straight", "20", "", "", "" },
            new[] { "C3", "Curve", "", "Right", "90", "5" },
            new[] { "West", "Straight", "10,5", "", "", "" },
            new[] { "C4", "Curve", "", "Right", "90", "5" }
        };

        [Test]
        public void Read_ClosedRectangle_BuildsValidClosedTrackWithDefaultTargetLength()
        {
            var parameters = new[] { new[] { "Parameter", "Value" }, new[] { "InitialHeading_deg", "0" } };
            using (var stream = CreateWorkbook(parameters, ClosedRectangleSegments))
            {
                var network = TrackFileReader.Read(stream);
                var path = network.Edges[0].Path;

                Assert.IsTrue(network.IsRing);
                Assert.AreEqual(8, path.Segments.Count);
                Assert.AreEqual(10.5f, path.Segments[2].LengthMeters, 0.0001f);
                Assert.IsTrue(path.IsClosed);
                Assert.AreEqual(92.416f, path.TotalLengthMeters, 0.01f);
            }
        }

        [Test]
        public void Read_UnknownParameter_ReportsTheName()
        {
            var parameters = new[] { new[] { "Parameter", "Value" }, new[] { "Headin_deg", "0" } };
            using (var stream = CreateWorkbook(parameters, ClosedRectangleSegments))
            {
                var exception = Assert.Throws<InvalidDataException>(() => TrackFileReader.Read(stream));
                StringAssert.Contains("Headin_deg", exception.Message);
            }
        }

        [Test]
        public void Read_InvalidSegmentType_ReportsSheetAndRow()
        {
            var segments = new[]
            {
                new[] { "Label", "Type", "Length_m", "Direction", "Angle_deg", "Radius_m" },
                new[] { "Bad", "Spiral", "20", "", "", "" }
            };
            using (var stream = CreateWorkbook(new[] { new[] { "Parameter", "Value" } }, segments))
            {
                var exception = Assert.Throws<InvalidDataException>(() => TrackFileReader.Read(stream));
                StringAssert.Contains("row 2", exception.Message);
            }
        }

        [Test]
        public void Read_LayouterSheet_BuildsSplitWithBranchAndSwitchesRoute()
        {
            var layout = new[]
            {
                new[] { "+ proto type", "+ node name", "ConnPre", "ConnExit", "ConnEntry", "Length", "Angle", "Radius" },
                new[] { "BASIC_RollerConveyor", "R1", "", "", "", "6000", "", "" },
                new[] { "EMS_Track", "T1", "", "", "", "20000", "", "" },
                new[] { "EMS_CurveRight", "C2", "T1", "Q0", "I0", "", "90", "5000" },
                new[] { "EMS_Track", "T3", "C2", "Q0", "I0", "9500", "", "" },
                new[] { "EMS_SwitchLeftOut", "S4", "T3", "Q0", "I0", "1000", "45", "5000" },
                new[] { "EMS_CurveLeft", "B1", "S4", "Q0", "I0", "", "45", "5000" },
                new[] { "EMS_Track", "B2", "B1", "Q0", "I0", "3000", "", "" },
                new[] { "EMS_CurveRight", "C5", "S4", "Q1", "I0", "", "90", "5000" },
                new[] { "EMS_Track", "T6", "C5", "Q0", "I0", "20000", "", "" },
                new[] { "EMS_CurveRight", "C7", "T6", "Q0", "I0", "", "90", "5000" },
                new[] { "EMS_Track", "T8", "C7", "Q0", "I0", "10500", "", "" },
                new[] { "EMS_CurveRight", "C9", "T8", "Q0", "I0", "", "90", "5000" }
            };
            using (var stream = CreateSingleSheetWorkbook("Arkusz1", layout))
            {
                var network = TrackFileReader.Read(stream);
                var split = network.FindNode("S4");

                Assert.IsFalse(network.IsRing);
                Assert.AreEqual(2, network.Edges.Count);
                Assert.IsNotNull(split);
                Assert.AreEqual(TrackNodeKind.Split, split.Kind);
                Assert.AreEqual(2, split.OutEdges.Count);

                // Default state is the straight exit, which closes the main loop.
                var main = network.Edges[0];
                Assert.AreEqual(1, split.SelectedOutIndex);
                Assert.AreSame(main, network.NextEdge(main));
                Assert.IsTrue(network.IsMainRouteClosed);
                Assert.AreEqual(92.416f, network.MainRouteLengthMeters, 0.01f);

                split.ForceOutIndex(0);
                Assert.AreNotSame(main, network.NextEdge(main));
                Assert.IsNull(network.NextEdge(network.NextEdge(main)));
            }
        }

        [Test]
        public void Read_LayouterSheet_UnknownElement_NamesIt()
        {
            var layout = new[]
            {
                new[] { "+ proto type", "+ node name", "ConnPre", "ConnExit", "ConnEntry", "Length", "Angle", "Radius" },
                new[] { "EMS_Track", "T1", "", "", "", "20000", "", "" },
                new[] { "EMS_Gizmo", "G2", "T1", "Q0", "I0", "5000", "", "" }
            };
            using (var stream = CreateSingleSheetWorkbook("Arkusz1", layout))
            {
                var exception = Assert.Throws<InvalidDataException>(() => TrackFileReader.Read(stream));
                StringAssert.Contains("G2", exception.Message);
            }
        }

        internal static TrackNetwork ReadLayout(string[][] rows)
        {
            var header = new[]
            {
                "+ proto type", "+ node name", "ConnPre", "ConnExit", "ConnEntry", "Length", "Angle", "Radius",
                "Length01", "Length02", "SwitchZeroPosIndex", "LiftRange", "ShuttleRange", "RotaryRange", "PosOffY"
            };
            var layout = new List<string[]> { header };
            foreach (var row in rows)
            {
                var padded = new string[header.Length];
                for (var i = 0; i < padded.Length; i++)
                    padded[i] = i < row.Length ? row[i] : string.Empty;
                layout.Add(padded);
            }
            using (var stream = CreateSingleSheetWorkbook("Arkusz1", layout.ToArray()))
                return TrackFileReader.Read(stream);
        }

        [Test]
        public void Read_LayouterSheet_TwoWayAndThreeWaySwitches_BuildOneEdgePerBranch()
        {
            var twoWay = ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "10000" },
                new[] { "EMS_Switch2WayOut", "S2", "T1", "Q0", "I0", "", "30 30", "3000 3000", "0 0", "0 0" },
                new[] { "EMS_Track", "TL", "S2", "Q0", "I0", "6000" },
                new[] { "EMS_Track", "TR", "S2", "Q1", "I0", "6000" }
            });
            var node = twoWay.FindNode("S2");
            Assert.AreEqual(TrackNodeKind.Split, node.Kind);
            Assert.AreEqual(2, node.OutEdges.Count);
            Assert.AreEqual(twoWay.FindEdge("TL").LengthMeters, twoWay.FindEdge("TR").LengthMeters, 0.001f);
            Assert.AreEqual(1, node.SelectedOutIndex, "SwitchZeroPosIndex 0 is the right track.");

            var threeWay = ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "10000" },
                new[] { "EMS_Switch3WayOut", "S3", "T1", "Q0", "I0", "", "30 30", "3000 3000", "0 0", "0 0", "1" },
                new[] { "EMS_Track", "TL", "S3", "Q0", "I0", "6000" },
                new[] { "EMS_Track", "TM", "S3", "Q1", "I0", "6000" },
                new[] { "EMS_Track", "TR", "S3", "Q2", "I0", "6000" }
            });
            var node3 = threeWay.FindNode("S3");
            Assert.AreEqual(3, node3.OutEdges.Count);
            Assert.AreEqual(1, node3.SelectedOutIndex, "SwitchZeroPosIndex 1 is the middle track.");
            Assert.AreSame(threeWay.FindEdge("TM"), threeWay.NextEdge(threeWay.FindEdge("T1")));
        }

        [Test]
        public void Read_LayouterSheet_TrackLift_ConnectsOnlyTheSelectedLevel()
        {
            var network = ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "10000" },
                new[] { "EMS_TrackLift", "L1", "T1", "Q0", "I0", "2000", "", "", "", "", "", "0 3000" },
                new[] { "EMS_Track", "TA", "L1", "Q0", "I0", "5000" },
                new[] { "EMS_Track", "TB", "L1", "Q1", "I0", "5000" },
                new[] { "EMS_Track", "TC", "L1", "I1", "Q0", "5000" }
            });
            var lift = network.FindNode("L1");
            var t1 = network.FindEdge("T1");
            var tc = network.FindEdge("TC");

            Assert.AreEqual(TrackNodeKind.Transfer, lift.Kind);
            Assert.AreEqual(2, lift.OutEdges.Count);
            Assert.IsTrue(lift.HasVerticalMovement);
            Assert.IsTrue(lift.TryGetAdjacentVerticalPosition(1, out var upperPosition));
            Assert.AreEqual(1, upperPosition);
            Assert.IsFalse(lift.TryGetAdjacentVerticalPosition(-1, out _));
            Assert.AreSame(network.FindEdge("TA"), network.NextEdge(t1));
            Assert.IsNull(network.NextEdge(tc), "The upper input is not connected while the lift is down.");

            lift.ForceOutIndex(1);
            Assert.IsTrue(lift.TryGetAdjacentVerticalPosition(-1, out var lowerPosition));
            Assert.AreEqual(0, lowerPosition);
            Assert.IsFalse(lift.TryGetAdjacentVerticalPosition(1, out _));
            Assert.AreSame(network.FindEdge("TB"), network.NextEdge(tc));
            Assert.IsNull(network.NextEdge(t1));
            Assert.AreEqual(3f, network.FindEdge("TB").SampleAt(0f).Position.y, 0.01f);
        }

        [Test]
        public void Read_LayouterSheet_TrackLift_SingleRangeValueIsTravelFromZero()
        {
            var network = ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "10000" },
                new[] { "EMS_TrackLift", "E1", "T1", "Q0", "I0", "2000", "", "", "", "", "", "-3000" }
            });
            var lift = network.FindNode("E1");

            Assert.AreEqual(2, lift.OutEdges.Count);
            Assert.AreEqual(0, lift.SelectedOutIndex);
            Assert.IsTrue(lift.TryGetAdjacentVerticalPosition(-1, out var lowered));
            Assert.AreEqual(-3f, lift.OutEdges[lowered].SampleAt(0f).Position.y, 0.01f);
        }

        // PosOffY is the 15th column; LiftRange the 12th.
        internal static readonly string[][] LoweringLiftLayout =
        {
            new[] { "EMS_Track", "T1", "", "", "", "10000" },
            new[] { "EMS_TrackLift", "E1", "T1", "Q0", "I0", "4000", "", "", "", "", "", "4000", "", "", "-4000" },
            new[] { "EMS_Track", "T2", "E1", "Q0", "I0", "10000" },
            new[] { "EMS_TrackLift", "E2", "T2", "Q0", "I0", "4000", "", "", "", "", "", "4000" },
            new[] { "EMS_Track", "T3", "E2", "Q0", "I0", "5000", "", "", "", "", "", "", "", "", "4000" }
        };

        [Test]
        public void Read_LayouterSheet_PosOffY_LowersTheTrackAfterALift()
        {
            var network = ReadLayout(LoweringLiftLayout);

            Assert.AreEqual(0f, network.FindEdge("T1").SampleAt(0f).Position.y, 0.001f);
            Assert.AreEqual(-4f, network.FindEdge("T2").SampleAt(0f).Position.y, 0.001f);
            Assert.AreEqual(-4f, network.FindEdge("T2").SampleAt(network.FindEdge("T2").LengthMeters).Position.y, 0.001f);
            Assert.AreEqual(0f, network.FindEdge("T3").SampleAt(0f).Position.y, 0.001f, "T3 is raised by its own PosOffY.");
        }

        [Test]
        public void Read_LayouterSheet_LiftBetweenLevels_BoardsAtTheTopAndLeavesAtTheBottom()
        {
            var network = ReadLayout(LoweringLiftLayout);
            var down = network.FindNode("E1");
            var up = network.FindNode("E2");

            Assert.IsTrue(down.IsCarryLift);
            Assert.AreEqual(1, down.CarryEntryPosition, "T1 is level with the raised platform.");
            Assert.AreEqual(0, down.CarryExitPosition, "T2 is level with the lowered platform.");
            Assert.IsTrue(up.IsCarryLift);
            Assert.AreEqual(0, up.CarryEntryPosition);
            Assert.AreEqual(1, up.CarryExitPosition);
            CollectionAssert.AreEqual(new[] { "T1", "T2", "T3" }, NamesOf(network.MainRoute),
                "The route runs through the lifts whatever their position.");
            Assert.IsNull(network.NextEdge(network.FindEdge("T1")), "The lift starts lowered, so T1 is not served.");
        }

        private static List<string> NamesOf(IReadOnlyList<TrackEdge> edges)
        {
            var names = new List<string>();
            foreach (var edge in edges)
                names.Add(edge.Name);
            return names;
        }

        [Test]
        public void Read_KiaDoorWorkbook_PlacesT21BelowTheRestBetweenTwoLifts()
        {
            var path = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "szyna_kia_door.xlsm"));
            if (!File.Exists(path))
                Assert.Ignore("szyna_kia_door.xlsm is not in the project folder.");

            var network = TrackFileReader.Read(path);

            Assert.AreEqual(-4f, network.FindEdge("T21").SampleAt(0f).Position.y, 0.001f, "T21 lies 4 m below T19.");
            Assert.AreEqual(0f, network.FindEdge("T22_1").SampleAt(0f).Position.y, 0.001f, "T22_1 is back at the upper level.");
            foreach (var name in new[] { "E20", "E22", "E53", "E55", "E67", "E69" })
            {
                var lift = network.FindNode(name);
                Assert.IsNotNull(lift, name);
                Assert.IsTrue(lift.IsCarryLift, name + " carries trolleys between the levels.");
                Assert.AreEqual(2, lift.OutEdges.Count, name);
            }
            Assert.IsTrue(network.IsMainRouteClosed, "The route returns to its start through the lifts.");
        }

        [Test]
        public void Read_LayouterSheet_ShuttleLiftRotary_UnnumberedPortMeansFirstPosition()
        {
            var network = ReadLayout(new[]
            {
                new[] { "EMS_Track", "T1", "", "", "", "5000" },
                new[] { "EMS_SwitchShuttleLiftRotary", "X1", "T1", "Q0", "I0", "2000", "", "", "", "", "", "0 2000", "0 1500", "0" },
                new[] { "EMS_Track", "TA", "X1", "Q000", "I0", "5000" },
                new[] { "EMS_Track", "TB", "X1", "Q110", "I0", "5000" }
            });
            var node = network.FindNode("X1");

            Assert.AreEqual(TrackNodeKind.Transfer, node.Kind);
            Assert.AreEqual(4, node.OutEdges.Count);
            Assert.AreSame(network.FindEdge("TA"), network.NextEdge(network.FindEdge("T1")));
        }

        [Test]
        public void Read_NotAWorkbook_Throws()
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes("not a zip")))
                Assert.Throws<InvalidDataException>(() => TrackFileReader.Read(stream));
        }

        [Test]
        public void TryLoad_OpenTrack_IsRejectedWithClosureMessage()
        {
            var segments = new[]
            {
                new[] { "Label", "Type", "Length_m", "Direction", "Angle_deg", "Radius_m" },
                new[] { "Only", "Straight", "20", "", "", "" }
            };
            var path = Path.Combine(Path.GetTempPath(), "open-track-test.xlsx");
            try
            {
                using (var stream = CreateWorkbook(new[] { new[] { "Parameter", "Value" } }, segments))
                    File.WriteAllBytes(path, ((MemoryStream)stream).ToArray());

                Assert.IsFalse(TrackSource.TryLoad(path, out var configuration, out var error));
                Assert.IsNull(configuration);
                Assert.IsNotEmpty(error);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static Stream CreateWorkbook(string[][] parameters, string[][] segments)
        {
            var memory = new MemoryStream();
            using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
            {
                Write(archive, "xl/workbook.xml",
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                    "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>" +
                    "<sheet name=\"Parameters\" sheetId=\"1\" r:id=\"rId1\"/>" +
                    "<sheet name=\"Segments\" sheetId=\"2\" r:id=\"rId2\"/></sheets></workbook>");
                Write(archive, "xl/_rels/workbook.xml.rels",
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/>" +
                    "<Relationship Id=\"rId2\" Target=\"worksheets/sheet2.xml\"/></Relationships>");
                Write(archive, "xl/worksheets/sheet1.xml", SheetXml(parameters));
                Write(archive, "xl/worksheets/sheet2.xml", SheetXml(segments));
            }
            memory.Position = 0;
            return memory;
        }

        private static Stream CreateSingleSheetWorkbook(string sheetName, string[][] rows)
        {
            var memory = new MemoryStream();
            using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
            {
                Write(archive, "xl/workbook.xml",
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                    "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>" +
                    "<sheet name=\"" + sheetName + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
                Write(archive, "xl/_rels/workbook.xml.rels",
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
                Write(archive, "xl/worksheets/sheet1.xml", SheetXml(rows));
            }
            memory.Position = 0;
            return memory;
        }

        private static string SheetXml(string[][] rows)
        {
            var builder = new StringBuilder(
                "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
            for (var r = 0; r < rows.Length; r++)
            {
                builder.Append("<row r=\"").Append(r + 1).Append("\">");
                for (var c = 0; c < rows[r].Length; c++)
                {
                    if (rows[r][c].Length == 0)
                        continue;
                    builder.Append("<c r=\"").Append((char)('A' + c)).Append(r + 1).Append("\" t=\"inlineStr\"><is><t>")
                        .Append(rows[r][c]).Append("</t></is></c>");
                }
                builder.Append("</row>");
            }
            return builder.Append("</sheetData></worksheet>").ToString();
        }

        private static void Write(ZipArchive archive, string name, string content)
        {
            using (var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false)))
                writer.Write(content);
        }
    }
}
