using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace IndustrialConveyor.Simulation.Track
{
    /// <summary>
    /// Builds a <see cref="TrackNetwork"/> from a WinMOD SIMLINE Layouter sheet (lengths and radii in mm, see the LibEMS manual).
    /// Elements are placed through their predecessor links (ConnPre / ConnExit / ConnEntry); free ports that meet at the
    /// same point and heading are joined too, which closes loops the sheet leaves implicit.
    /// Supported: EMS_Track, EMS_Curve*(InOut), EMS_Switch{Left,Right,2Way,3Way}{In,Out} (split / merge nodes, branches ordered
    /// left to right = port index = code strip 01, 02, 03) and the movable tracks EMS_TrackLift, EMS_TrackLinear,
    /// EMS_SwitchParallel, EMS_SwitchRotary, EMS_SwitchShuttleLiftRotary (transfer nodes: position k joins I.k with Q.k).
    /// Heights are kept: lift ranges, and the PosOffY column (the height of an element's entry above its predecessor's
    /// exit, so a track after a lowering lift stays lower). Slopes (HeightOffset) are not. A lift whose entry track and
    /// exit track sit at different levels carries the trolley between them (see <see cref="TrackNode.IsCarryLift"/>).
    /// </summary>
    internal static class TrackLayoutReader
    {
        private const float JoinPositionToleranceMeters = 0.03f;
        private const float JoinHeadingToleranceDegrees = 2f;
        private const float DefaultInOutMillimeters = 300f;

        private enum ElementKind
        {
            Track,
            Curve,
            SwitchOut,
            SwitchIn,
            Transfer
        }

        private struct Frame
        {
            public Vector3 Position;
            public float Heading;
        }

        /// <summary>One branch of a switch or one curved track: optional straight in, an arc, optional straight out.</summary>
        private sealed class Branch
        {
            public bool IsStraight;
            public TrackTurnDirection Side;
            public float AngleDegrees;
            public float RadiusMeters;
            public float InMeters;
            public float OutMeters;
            public float StraightMeters;
            public string Kind;

            public float PathLengthMeters => IsStraight
                ? StraightMeters
                : InMeters + RadiusMeters * AngleDegrees * Mathf.Deg2Rad + OutMeters;

            /// <summary>Frame at the end of the branch when it starts at the origin heading along +Z.</summary>
            public Frame End()
            {
                if (IsStraight)
                    return new Frame { Position = new Vector3(0f, 0f, StraightMeters) };

                var arc = ArcEnd(Side, AngleDegrees, RadiusMeters);
                var heading = arc.Heading * Mathf.Deg2Rad;
                return new Frame
                {
                    Position = arc.Position + new Vector3(0f, 0f, InMeters) +
                               OutMeters * new Vector3(Mathf.Sin(heading), 0f, Mathf.Cos(heading)),
                    Heading = arc.Heading
                };
            }

            /// <summary>The segments in travel order; an input branch of a merge is the mirror image (out, arc, in).</summary>
            public List<TrackSegmentDefinition> Segments(string label, bool asInput)
            {
                var result = new List<TrackSegmentDefinition>();
                if (IsStraight)
                {
                    result.Add(TrackSegmentDefinition.Straight(label, StraightMeters));
                    return result;
                }

                var first = asInput ? OutMeters : InMeters;
                var last = asInput ? InMeters : OutMeters;
                if (first > 0f)
                    result.Add(TrackSegmentDefinition.Straight(label, first));
                result.Add(TrackSegmentDefinition.Curve(label, Side, AngleDegrees, RadiusMeters));
                if (last > 0f)
                    result.Add(TrackSegmentDefinition.Straight(label, last));
                return result;
            }
        }

        private sealed class LayoutElement
        {
            public int Row;
            public string Type;
            public string Name;
            public string Predecessor;
            public string Exit;
            public string Entry;
            public Dictionary<int, string> RowCells;
            public Dictionary<string, int> Columns;
            public int[] StripStart = { -1, -1, -1 };
            public int[] StripStop = { -1, -1, -1 };

            public ElementKind Kind;
            public readonly List<Branch> Branches = new List<Branch>();
            public int DefaultIndex;
            public float ZoneMeters;
            public float TransferLengthMeters;
            public List<string> PositionLabels;
            public Dictionary<string, int> PortIndex;
            public Dictionary<string, Frame> LocalPorts;
            public Frame Origin;
            public bool Placed;
            public bool Used;
            public TrackNode Node;
            public Vector3 NodeLocalPosition;

            /// <summary>Gets the height of this element's entry above the predecessor's exit in meters (the PosOffY column).</summary>
            public float EntryOffsetY;

            public string Cell(string column)
            {
                return Columns.TryGetValue(column, out var index) && RowCells.TryGetValue(index, out var text)
                    ? text.Trim()
                    : string.Empty;
            }
        }

        private readonly struct PortKey : IEquatable<PortKey>
        {
            public PortKey(LayoutElement element, string port)
            {
                Element = element;
                Port = port;
            }

            public LayoutElement Element { get; }
            public string Port { get; }
            public bool Equals(PortKey other) { return Element == other.Element && Port == other.Port; }
            public override bool Equals(object obj) { return obj is PortKey other && Equals(other); }
            public override int GetHashCode() { return (Element.GetHashCode() * 397) ^ Port.GetHashCode(); }
        }

        private sealed class ExplicitLink
        {
            public PortKey From;
            public PortKey To;
            public LayoutElement Declarer;
        }

        private sealed class EdgeDraft
        {
            public string Name;
            public Frame Start;
            public readonly List<TrackSegmentDefinition> Segments = new List<TrackSegmentDefinition>();
            public readonly List<string> Elements = new List<string>();
            public LayoutElement StartSwitch;
            public int StartIndex;
            public string FirstPassName;
            public LayoutElement EndSwitch;
            public string EndPort;
            public bool EndsOnStraightInput;
            public bool IsRing;
            public readonly List<int> BarcodeStarts = new List<int>();
            public readonly List<int> BarcodeStops = new List<int>();

            /// <summary>Adds segments of one element branch; its code strip value runs linearly over the whole branch.</summary>
            public void Add(IList<TrackSegmentDefinition> segments, LayoutElement element, int strip)
            {
                var total = 0f;
                foreach (var segment in segments)
                    total += SegmentLength(segment);

                var hasStrip = strip >= 0 && strip < element.StripStart.Length &&
                               element.StripStart[strip] >= 0 && element.StripStop[strip] >= 0;
                var cumulative = 0f;
                foreach (var segment in segments)
                {
                    var length = SegmentLength(segment);
                    Segments.Add(segment);
                    if (hasStrip && total > 0f)
                    {
                        var from = element.StripStart[strip];
                        var to = element.StripStop[strip];
                        BarcodeStarts.Add(Mathf.RoundToInt(from + (to - from) * (cumulative / total)));
                        BarcodeStops.Add(Mathf.RoundToInt(from + (to - from) * ((cumulative + length) / total)));
                    }
                    else
                    {
                        BarcodeStarts.Add(-1);
                        BarcodeStops.Add(-1);
                    }
                    cumulative += length;
                }
            }
        }

        private static float SegmentLength(TrackSegmentDefinition segment)
        {
            return segment.Type == TrackSegmentType.Straight
                ? segment.StraightLengthMeters
                : segment.RadiusMeters * segment.AngleDegrees * Mathf.Deg2Rad;
        }

        /// <summary>Returns false when the sheet has no Layouter header row; throws for a malformed layout.</summary>
        public static bool TryRead(Dictionary<int, Dictionary<int, string>> rows, string sheetName, out TrackNetwork network)
        {
            network = null;
            var headerRow = 0;
            Dictionary<string, int> columns = null;
            var rowNumbers = new List<int>(rows.Keys);
            rowNumbers.Sort();
            foreach (var rowNumber in rowNumbers)
            {
                var candidate = HeaderColumns(rows[rowNumber]);
                if (candidate.ContainsKey("connpre"))
                {
                    headerRow = rowNumber;
                    columns = candidate;
                    break;
                }
            }
            if (headerRow == 0)
                return false;

            foreach (var required in new[] { "proto type", "node name", "connexit", "connentry", "length", "angle", "radius" })
            {
                if (!columns.ContainsKey(required))
                    throw new InvalidDataException($"Sheet '{sheetName}': Layouter header lacks the '{required}' column.");
            }

            var elements = new List<LayoutElement>();
            var byName = new Dictionary<string, LayoutElement>(StringComparer.Ordinal);
            foreach (var rowNumber in rowNumbers)
            {
                if (rowNumber <= headerRow)
                    continue;
                var row = rows[rowNumber];
                var type = Text(row, columns["proto type"]);
                if (!type.StartsWith("EMS_", StringComparison.OrdinalIgnoreCase))
                    continue;

                var name = Text(row, columns["node name"]);
                if (name.Length == 0)
                    throw new InvalidDataException($"Sheet '{sheetName}' row {rowNumber}: {type} has no element name.");
                if (byName.ContainsKey(name))
                    throw new InvalidDataException($"Sheet '{sheetName}' row {rowNumber}: duplicate element name '{name}'.");

                var exit = NormalizePort(Text(row, columns["connexit"]));
                var entry = NormalizePort(Text(row, columns["connentry"]));
                var element = new LayoutElement
                {
                    Row = rowNumber,
                    Type = type,
                    Name = name,
                    Predecessor = Text(row, columns["connpre"]).Trim('"').Trim(),
                    Exit = exit.Length == 0 ? "Q0" : exit,
                    Entry = entry.Length == 0 ? "I0" : entry,
                    RowCells = row,
                    Columns = columns
                };
                if (columns.TryGetValue("posoffy", out var offsetColumn) &&
                    TrackFileReader.TryParseNumber(Text(row, offsetColumn), out var offsetMillimeters))
                    element.EntryOffsetY = offsetMillimeters * 0.001f;
                Classify(element, sheetName);
                for (var strip = 0; strip < 3; strip++)
                {
                    var suffix = (strip + 1).ToString("00", CultureInfo.InvariantCulture);
                    if (!columns.TryGetValue("codestripstart" + suffix, out var startColumn) ||
                        !columns.TryGetValue("codestripstop" + suffix, out var stopColumn))
                        continue;
                    var startText = Text(row, startColumn);
                    var stopText = Text(row, stopColumn);
                    if (startText.Length == 0 && stopText.Length == 0)
                        continue;
                    if (!TrackFileReader.TryParseNumber(startText, out var start) ||
                        !TrackFileReader.TryParseNumber(stopText, out var stop))
                        throw new InvalidDataException(
                            $"Sheet '{sheetName}' row {rowNumber} ({name}): code strip {suffix} start/stop must be numbers " +
                            $"(got '{startText}' / '{stopText}').");
                    element.StripStart[strip] = Mathf.RoundToInt(start);
                    element.StripStop[strip] = Mathf.RoundToInt(stop);
                }
                elements.Add(element);
                byName[name] = element;
            }

            if (elements.Count == 0)
                throw new InvalidDataException($"Sheet '{sheetName}' contains no EMS track elements.");

            network = Build(elements, byName, sheetName);
            return true;
        }

        private static string NormalizePort(string text)
        {
            return text.Replace(".", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();
        }

        private static void Classify(LayoutElement element, string sheetName)
        {
            var where = $"Sheet '{sheetName}' row {element.Row} ({element.Name})";
            var type = element.Type;

            if (Is(type, "EMS_Track"))
            {
                var length = TrackLength(element, where);
                var branch = new Branch { IsStraight = true, StraightMeters = length };
                SetPass(element, ElementKind.Track, branch);
                return;
            }

            if (Is(type, "EMS_TrackLift") || Is(type, "EMS_TrackLinear") || Is(type, "EMS_SwitchParallel") ||
                Is(type, "EMS_SwitchRotary") || Is(type, "EMS_SwitchShuttleLiftRotary"))
            {
                ClassifyTransfer(element, where);
                return;
            }

            if (type.StartsWith("EMS_Curve", StringComparison.OrdinalIgnoreCase))
            {
                var side = SideOf(element.Type, where);
                var inOut = type.EndsWith("InOut", StringComparison.OrdinalIgnoreCase);
                var lengths = inOut ? InOutLengths(element, "length01", where) : new Vector2(0f, 0f);
                var branch = new Branch
                {
                    Side = side,
                    AngleDegrees = Number(element.Cell("angle"), "Angle", where),
                    RadiusMeters = Millimeters(element.Cell("radius"), "Radius", where),
                    InMeters = lengths.x,
                    OutMeters = lengths.y
                };
                SetPass(element, ElementKind.Curve, branch);
                return;
            }

            if (type.StartsWith("EMS_Switch", StringComparison.OrdinalIgnoreCase))
            {
                ClassifySwitch(element, where);
                return;
            }

            throw new InvalidDataException($"{where}: element type {type} is not supported (only EMS_Track*, EMS_Curve*, EMS_Switch*).");
        }

        private static bool Is(string type, string name)
        {
            return string.Equals(type, name, StringComparison.OrdinalIgnoreCase);
        }

        private static void SetPass(LayoutElement element, ElementKind kind, Branch branch)
        {
            element.Kind = kind;
            element.Branches.Add(branch);
            element.LocalPorts = new Dictionary<string, Frame>
            {
                ["I0"] = new Frame(),
                ["Q0"] = branch.End()
            };
        }

        private static float TrackLength(LayoutElement element, string where)
        {
            var text = element.Cell("length");
            return text.Length == 0 ? 2f : Millimeters(text, "Length", where);
        }

        private static Vector2 InOutLengths(LayoutElement element, string preferredColumn, string where)
        {
            var text = element.Cell(preferredColumn);
            if (text.Length == 0)
                text = element.Cell("length");
            var tokens = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                return new Vector2(DefaultInOutMillimeters * 0.001f, DefaultInOutMillimeters * 0.001f);
            if (tokens.Length < 2 || !TrackFileReader.TryParseNumber(tokens[0], out var inLength) ||
                !TrackFileReader.TryParseNumber(tokens[1], out var outLength) || inLength < 0f || outLength < 0f)
                throw new InvalidDataException($"{where}: In/Out lengths must be two numbers in mm (got '{text}').");
            return new Vector2(inLength * 0.001f, outLength * 0.001f);
        }

        private static List<float> Numbers(string text, string column, string where, params float[] defaults)
        {
            var result = new List<float>();
            foreach (var token in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!TrackFileReader.TryParseNumber(token, out var value))
                    throw new InvalidDataException($"{where}: {column} must hold numbers (got '{text}').");
                result.Add(value);
            }
            if (result.Count == 0)
                result.AddRange(defaults);
            return result;
        }

        private static float OneOrTwo(List<float> values, int index)
        {
            return values[Mathf.Min(index, values.Count - 1)];
        }

        private static void ClassifySwitch(LayoutElement element, string where)
        {
            var type = element.Type;
            var isOut = type.EndsWith("Out", StringComparison.OrdinalIgnoreCase);
            var isIn = type.EndsWith("In", StringComparison.OrdinalIgnoreCase);
            if (!isOut && !isIn)
                throw new InvalidDataException($"{where}: cannot tell whether {type} is incoming or outgoing.");
            var name = type.Substring("EMS_Switch".Length);
            name = name.Substring(0, name.Length - (isOut ? 3 : 2));

            if (string.Equals(name, "Left", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Right", StringComparison.OrdinalIgnoreCase))
            {
                var side = string.Equals(name, "Left", StringComparison.OrdinalIgnoreCase)
                    ? TrackTurnDirection.Left
                    : TrackTurnDirection.Right;
                var tokens = element.Cell("length").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                float inLength;
                float outLength;
                float straight;
                if (tokens.Length == 0)
                {
                    inLength = outLength = DefaultInOutMillimeters;
                    straight = 3000f;
                }
                else if (tokens.Length == 1)
                {
                    // Established usage in project layouts: one value is the straight length, the curve has no straight ends.
                    if (!TrackFileReader.TryParseNumber(tokens[0], out straight))
                        throw new InvalidDataException($"{where}: Length must be a number (got '{tokens[0]}').");
                    inLength = outLength = 0f;
                }
                else if (tokens.Length >= 3 && TrackFileReader.TryParseNumber(tokens[0], out inLength) &&
                         TrackFileReader.TryParseNumber(tokens[1], out outLength) &&
                         TrackFileReader.TryParseNumber(tokens[2], out straight))
                {
                }
                else
                {
                    throw new InvalidDataException(
                        $"{where}: Length must be 'In Out Straight' in mm (got '{element.Cell("length")}').");
                }

                var curve = new Branch
                {
                    Side = side,
                    AngleDegrees = Number(element.Cell("angle"), "Angle", where),
                    RadiusMeters = Millimeters(element.Cell("radius"), "Radius", where),
                    InMeters = inLength * 0.001f,
                    OutMeters = outLength * 0.001f,
                    Kind = side == TrackTurnDirection.Left ? "left branch" : "right branch"
                };
                var straightBranch = new Branch
                {
                    IsStraight = true,
                    StraightMeters = AutoStraight(straight * 0.001f, curve),
                    Kind = "straight"
                };
                if (side == TrackTurnDirection.Left)
                    SetSwitch(element, isOut, 2, curve, straightBranch);
                else
                    SetSwitch(element, isOut, 2, straightBranch, curve);
                return;
            }

            var left = new Branch { Side = TrackTurnDirection.Left, Kind = "left branch" };
            var right = new Branch { Side = TrackTurnDirection.Right, Kind = "right branch" };
            var angles = Numbers(element.Cell("angle"), "Angle", where, 45f);
            var radii = Numbers(element.Cell("radius"), "Radius", where, 1000f);
            left.AngleDegrees = OneOrTwo(angles, 0);
            right.AngleDegrees = OneOrTwo(angles, 1);
            left.RadiusMeters = OneOrTwo(radii, 0) * 0.001f;
            right.RadiusMeters = OneOrTwo(radii, 1) * 0.001f;
            if (left.AngleDegrees <= 0f || right.AngleDegrees <= 0f || left.RadiusMeters <= 0f || right.RadiusMeters <= 0f)
                throw new InvalidDataException($"{where}: Angle and Radius must be greater than zero.");
            var leftLengths = InOutLengths(element, "length01", where);
            var rightLengths = InOutLengths(element, "length02", where);
            left.InMeters = leftLengths.x;
            left.OutMeters = leftLengths.y;
            right.InMeters = rightLengths.x;
            right.OutMeters = rightLengths.y;

            if (string.Equals(name, "2Way", StringComparison.OrdinalIgnoreCase))
            {
                SetSwitch(element, isOut, 2, left, right);
                return;
            }
            if (string.Equals(name, "3Way", StringComparison.OrdinalIgnoreCase))
            {
                var straightText = element.Cell("length");
                var straightMillimeters = 0f;
                if (straightText.Length > 0 && !TrackFileReader.TryParseNumber(straightText, out straightMillimeters))
                    throw new InvalidDataException($"{where}: Length (straight) must be a number (got '{straightText}').");
                var straight = new Branch
                {
                    IsStraight = true,
                    StraightMeters = AutoStraight(straightMillimeters * 0.001f, left, right),
                    Kind = "straight"
                };
                SetSwitch(element, isOut, 3, left, straight, right);
                return;
            }

            throw new InvalidDataException($"{where}: element type {type} is not supported.");
        }

        /// <summary>Straight length 0 means automatic: as far as the curved branches reach along the track.</summary>
        private static float AutoStraight(float meters, params Branch[] curves)
        {
            if (meters > 0f)
                return meters;
            var reach = 0f;
            foreach (var curve in curves)
                reach = Mathf.Max(reach, curve.End().Position.z);
            return reach;
        }

        private static void SetSwitch(LayoutElement element, bool isOut, int count, params Branch[] branches)
        {
            element.Kind = isOut ? ElementKind.SwitchOut : ElementKind.SwitchIn;
            element.Branches.AddRange(branches);
            element.PortIndex = new Dictionary<string, int>();
            element.LocalPorts = new Dictionary<string, Frame>();
            var zero = 0;
            var zeroText = element.Cell("switchzeroposindex");
            if (zeroText.Length > 0 && TrackFileReader.TryParseNumber(zeroText, out var zeroValue))
                zero = Mathf.RoundToInt(zeroValue);
            // SwitchZeroPosIndex counts from the right track (0), ports and strips from the left.
            element.DefaultIndex = Mathf.Clamp(count - 1 - zero, 0, count - 1);

            var straightReach = 0f;
            var maxReach = 0f;
            for (var i = 0; i < branches.Length; i++)
            {
                var end = branches[i].End();
                maxReach = Mathf.Max(maxReach, end.Position.z);
                if (branches[i].IsStraight)
                    straightReach = branches[i].StraightMeters;
                var portName = (isOut ? "Q" : "I") + i.ToString(CultureInfo.InvariantCulture);
                element.PortIndex[portName] = i;
                element.LocalPorts[portName] = isOut
                    ? end
                    : new Frame
                    {
                        // The input branch is the mirror image of an output branch: it runs into the merge point at the origin.
                        Position = new Vector3(end.Position.x, 0f, -end.Position.z),
                        Heading = -end.Heading
                    };
            }
            element.LocalPorts[isOut ? "I0" : "Q0"] = new Frame();
            element.ZoneMeters = (straightReach > 0f ? straightReach : maxReach) + 0.5f;
        }

        /// <summary>Lift / shuttle / rotary / linear tracks: position k of the range lists joins port I.k with Q.k.</summary>
        private static void ClassifyTransfer(LayoutElement element, string where)
        {
            var type = element.Type;
            var shuttle = new List<float> { 0f };
            var lift = new List<float> { 0f };
            var rotary = new List<float> { 0f };
            var linear = new List<float> { 0f };
            var zeroShuttle = 0;
            var zeroLift = 0;
            var zeroRotary = 0;
            var zeroLinear = 0;
            var useShuttle = Is(type, "EMS_SwitchParallel") || Is(type, "EMS_SwitchShuttleLiftRotary");
            var useLift = Is(type, "EMS_TrackLift") || Is(type, "EMS_SwitchShuttleLiftRotary");
            var useRotary = Is(type, "EMS_SwitchRotary") || Is(type, "EMS_SwitchShuttleLiftRotary");
            var useLinear = Is(type, "EMS_TrackLinear");

            if (useShuttle)
            {
                shuttle = Numbers(element.Cell("shuttlerange"), "ShuttleRange", where, 3000f);
                zeroShuttle = ZeroIndex(element, "shuttlezeroposindex", shuttle.Count);
            }
            if (useLift)
            {
                lift = Numbers(element.Cell("liftrange"), "LiftRange", where, 1000f);
                // A single value (for example "-5000") is the travel from the zero position, so the lift has two levels.
                if (lift.Count == 1 && !Mathf.Approximately(lift[0], 0f))
                    lift.Insert(0, 0f);
                zeroLift = ZeroIndex(element, "liftzeroposindex", lift.Count);
            }
            if (useRotary)
            {
                rotary = Numbers(element.Cell("rotaryrange"), "RotaryRange", where, 90f);
                zeroRotary = ZeroIndex(element, "rotaryzeroposindex", rotary.Count);
            }
            if (useLinear)
            {
                linear = Numbers(element.Cell("linearrange"), "LinearRange", where, 1000f);
                zeroLinear = ZeroIndex(element, "linearzeroposindex", linear.Count);
            }

            var length = TrackLength(element, where);
            var triple = Is(type, "EMS_SwitchShuttleLiftRotary");
            element.Kind = ElementKind.Transfer;
            element.TransferLengthMeters = length;
            element.ZoneMeters = length;
            element.PortIndex = new Dictionary<string, int>();
            element.LocalPorts = new Dictionary<string, Frame>();
            element.PositionLabels = new List<string>();

            var index = 0;
            for (var a = 0; a < shuttle.Count; a++)
            {
                for (var b = 0; b < lift.Count; b++)
                {
                    for (var c = 0; c < rotary.Count; c++)
                    {
                        for (var d = 0; d < linear.Count; d++)
                        {
                            var heading = rotary[c];
                            var radians = heading * Mathf.Deg2Rad;
                            var direction = new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
                            var center = new Vector3(-shuttle[a] * 0.001f, lift[b] * 0.001f, linear[d] * 0.001f + length * 0.5f);
                            var entry = center - direction * (length * 0.5f);
                            var exit = center + direction * (length * 0.5f);
                            var suffix = triple
                                ? a.ToString(CultureInfo.InvariantCulture) + b.ToString(CultureInfo.InvariantCulture) +
                                  c.ToString(CultureInfo.InvariantCulture)
                                : index.ToString(CultureInfo.InvariantCulture);
                            element.PortIndex["I" + suffix] = index;
                            element.PortIndex["Q" + suffix] = index;
                            element.LocalPorts["I" + suffix] = new Frame { Position = entry, Heading = heading };
                            element.LocalPorts["Q" + suffix] = new Frame { Position = exit, Heading = heading };
                            element.PositionLabels.Add(PositionLabel(useShuttle, useLift, useRotary, useLinear,
                                shuttle[a], lift[b], rotary[c], linear[d], index));
                            if (a == zeroShuttle && b == zeroLift && c == zeroRotary && d == zeroLinear)
                                element.DefaultIndex = index;
                            index++;
                        }
                    }
                }
            }
            element.NodeLocalPosition = (element.LocalPorts["I" + (triple ? "000" : "0")].Position +
                                         element.LocalPorts["Q" + (triple ? "000" : "0")].Position) * 0.5f;
        }

        private static string PositionLabel(bool shuttle, bool lift, bool rotary, bool linear, float s, float l, float r,
            float z, int index)
        {
            var parts = new List<string>();
            if (shuttle)
                parts.Add($"side {s:0}");
            if (lift)
                parts.Add($"lift {l:0}");
            if (rotary)
                parts.Add($"rot {r:0}");
            if (linear)
                parts.Add($"fwd {z:0}");
            return $"pos {index}" + (parts.Count > 0 ? " (" + string.Join(", ", parts) + ")" : string.Empty);
        }

        private static int ZeroIndex(LayoutElement element, string column, int count)
        {
            var text = element.Cell(column);
            return text.Length > 0 && TrackFileReader.TryParseNumber(text, out var value)
                ? Mathf.Clamp(Mathf.RoundToInt(value), 0, count - 1)
                : 0;
        }

        private static TrackTurnDirection SideOf(string type, string where)
        {
            if (type.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0)
                return TrackTurnDirection.Left;
            if (type.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0)
                return TrackTurnDirection.Right;
            throw new InvalidDataException($"{where}: cannot tell the side of {type}.");
        }

        private static Frame ArcEnd(TrackTurnDirection side, float angleDegrees, float radiusMeters)
        {
            var sign = side == TrackTurnDirection.Right ? 1f : -1f;
            var angle = angleDegrees * Mathf.Deg2Rad;
            return new Frame
            {
                Position = new Vector3(sign * radiusMeters * (1f - Mathf.Cos(angle)), 0f, radiusMeters * Mathf.Sin(angle)),
                Heading = sign * angleDegrees
            };
        }

        private static Vector3 Rotate(Vector3 local, float headingDegrees)
        {
            var radians = headingDegrees * Mathf.Deg2Rad;
            var sin = Mathf.Sin(radians);
            var cos = Mathf.Cos(radians);
            return new Vector3(local.x * cos + local.z * sin, local.y, -local.x * sin + local.z * cos);
        }

        private static Frame GlobalPort(LayoutElement element, string port)
        {
            var local = element.LocalPorts[port];
            return new Frame
            {
                Position = element.Origin.Position + Rotate(local.Position, element.Origin.Heading),
                Heading = element.Origin.Heading + local.Heading
            };
        }

        private static TrackNetwork Build(List<LayoutElement> elements, Dictionary<string, LayoutElement> byName, string sheetName)
        {
            var links = new Dictionary<PortKey, PortKey>();
            var explicitLinks = new List<ExplicitLink>();
            foreach (var element in elements)
            {
                if (element.Predecessor.Length == 0 || !byName.TryGetValue(element.Predecessor, out var predecessor))
                    continue;
                var where = $"Sheet '{sheetName}' row {element.Row} ({element.Name})";
                var exitName = ImplicitPort(predecessor, element.Exit);
                var entryName = ImplicitPort(element, element.Entry);
                RequirePort(predecessor, exitName, where);
                RequirePort(element, entryName, where);

                var flowsForward = element.Exit.StartsWith("Q", StringComparison.OrdinalIgnoreCase) &&
                                   element.Entry.StartsWith("I", StringComparison.OrdinalIgnoreCase);
                var flowsBackward = element.Exit.StartsWith("I", StringComparison.OrdinalIgnoreCase) &&
                                    element.Entry.StartsWith("Q", StringComparison.OrdinalIgnoreCase);
                if (!flowsForward && !flowsBackward)
                    throw new InvalidDataException(
                        $"{where}: ConnExit '{element.Exit}' and ConnEntry '{element.Entry}' must be one Q and one I port.");

                var predecessorPort = new PortKey(predecessor, exitName);
                var ownPort = new PortKey(element, entryName);
                var from = flowsForward ? predecessorPort : ownPort;
                var to = flowsForward ? ownPort : predecessorPort;
                if (links.ContainsKey(from) || links.ContainsValue(to))
                    throw new InvalidDataException(
                        $"{where}: port {from.Element.Name}.{from.Port} or {to.Element.Name}.{to.Port} is connected twice.");
                links[from] = to;
                explicitLinks.Add(new ExplicitLink { From = from, To = to, Declarer = element });
            }

            var root = elements.Find(element => element.Predecessor.Length == 0 || !byName.ContainsKey(element.Predecessor));
            if (root == null)
                throw new InvalidDataException($"Sheet '{sheetName}': no start element (an EMS element without predecessor) found.");
            Place(root, explicitLinks, elements, sheetName);
            SnapTransferLinks(explicitLinks, links);
            JoinCoincidentPorts(elements, links);

            var drafts = ExtractEdges(elements, links, root, sheetName);
            return AssembleNetwork(drafts, elements, root, sheetName);
        }

        /// <summary>The unnumbered I0/Q0 of an element whose ports carry three digits means the first position (I000/Q000).</summary>
        private static string ImplicitPort(LayoutElement element, string port)
        {
            if (!element.LocalPorts.ContainsKey(port) && element.LocalPorts.ContainsKey(port + "00"))
                return port + "00";
            return port;
        }

        private static void RequirePort(LayoutElement element, string port, string where)
        {
            if (!element.LocalPorts.ContainsKey(port))
                throw new InvalidDataException($"{where}: {element.Name} ({element.Type}) has no port '{port}'.");
        }

        private static void Place(LayoutElement root, List<ExplicitLink> explicitLinks,
            List<LayoutElement> elements, string sheetName)
        {
            root.Placed = true;
            var queue = new Queue<LayoutElement>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var link in explicitLinks)
                {
                    PortKey known;
                    PortKey other;
                    if (link.From.Element == current && !link.To.Element.Placed)
                    {
                        known = link.From;
                        other = link.To;
                    }
                    else if (link.To.Element == current && !link.From.Element.Placed)
                    {
                        known = link.To;
                        other = link.From;
                    }
                    else
                    {
                        continue;
                    }

                    // The PosOffY column of the element that declares the link lifts its entry above the predecessor's exit.
                    var offsetY = link.Declarer == other.Element ? other.Element.EntryOffsetY : -known.Element.EntryOffsetY;
                    var anchor = GlobalPort(known.Element, known.Port);
                    var local = other.Element.LocalPorts[other.Port];
                    var heading = anchor.Heading - local.Heading;
                    other.Element.Origin = new Frame
                    {
                        Position = anchor.Position - Rotate(local.Position, heading) + Vector3.up * offsetY,
                        Heading = heading
                    };
                    other.Element.Placed = true;
                    queue.Enqueue(other.Element);
                }
            }

            foreach (var element in elements)
            {
                if (!element.Placed)
                    throw new InvalidDataException(
                        $"Sheet '{sheetName}' row {element.Row}: {element.Name} is not connected to the first element ({root.Name}).");
            }
        }

        /// <summary>
        /// A track joined to a lift port that sits at another level is really served at the lift position whose port is
        /// level with the track: the lift moves its platform between the levels of its entry and exit tracks.
        /// </summary>
        private static void SnapTransferLinks(List<ExplicitLink> explicitLinks, Dictionary<PortKey, PortKey> links)
        {
            foreach (var link in explicitLinks)
            {
                var from = link.From;
                var to = link.To;
                if (from.Element.Kind != ElementKind.Transfer && to.Element.Kind != ElementKind.Transfer)
                    continue;
                if (!links.TryGetValue(from, out var current) || !current.Equals(to))
                    continue;

                var fromFrame = GlobalPort(from.Element, from.Port);
                var toFrame = GlobalPort(to.Element, to.Port);
                if (PortsCoincide(fromFrame, toFrame))
                    continue;

                if (to.Element.Kind == ElementKind.Transfer && TryFindLevelPort(to.Element, 'I', fromFrame, links, out var newTo))
                {
                    links.Remove(from);
                    links[from] = newTo;
                }
                else if (from.Element.Kind == ElementKind.Transfer &&
                         TryFindLevelPort(from.Element, 'Q', toFrame, links, out var newFrom))
                {
                    links.Remove(from);
                    links[newFrom] = to;
                }
            }
        }

        private static bool PortsCoincide(Frame first, Frame second)
        {
            return Vector3.Distance(first.Position, second.Position) <= JoinPositionToleranceMeters &&
                   Mathf.Abs(Mathf.DeltaAngle(first.Heading, second.Heading)) <= JoinHeadingToleranceDegrees;
        }

        private static bool TryFindLevelPort(LayoutElement element, char prefix, Frame target,
            Dictionary<PortKey, PortKey> links, out PortKey found)
        {
            foreach (var port in element.LocalPorts.Keys)
            {
                if (port[0] != prefix)
                    continue;
                var key = new PortKey(element, port);
                var taken = prefix == 'I' ? links.ContainsValue(key) : links.ContainsKey(key);
                if (!taken && PortsCoincide(GlobalPort(element, port), target))
                {
                    found = key;
                    return true;
                }
            }
            found = default;
            return false;
        }

        private static void JoinCoincidentPorts(List<LayoutElement> elements, Dictionary<PortKey, PortKey> links)
        {
            var freeOutputs = new List<PortKey>();
            var freeInputs = new List<PortKey>();
            var linkedTargets = new HashSet<PortKey>(links.Values);
            foreach (var element in elements)
            {
                foreach (var port in element.LocalPorts.Keys)
                {
                    var key = new PortKey(element, port);
                    if (port.StartsWith("Q", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!links.ContainsKey(key))
                            freeOutputs.Add(key);
                    }
                    else if (!linkedTargets.Contains(key))
                    {
                        freeInputs.Add(key);
                    }
                }
            }

            foreach (var output in freeOutputs)
            {
                var outputFrame = GlobalPort(output.Element, output.Port);
                foreach (var input in freeInputs)
                {
                    if (linkedTargets.Contains(input) || input.Element == output.Element)
                        continue;
                    var inputFrame = GlobalPort(input.Element, input.Port);
                    var headingGap = Mathf.Abs(Mathf.DeltaAngle(outputFrame.Heading, inputFrame.Heading));
                    if (Vector3.Distance(outputFrame.Position, inputFrame.Position) <= JoinPositionToleranceMeters &&
                        headingGap <= JoinHeadingToleranceDegrees)
                    {
                        links[output] = input;
                        linkedTargets.Add(input);
                        break;
                    }
                }
            }
        }

        private static int BranchOf(LayoutElement element, string port)
        {
            return element.PortIndex != null && element.PortIndex.TryGetValue(port, out var index) ? index : 0;
        }

        private static List<EdgeDraft> ExtractEdges(List<LayoutElement> elements, Dictionary<PortKey, PortKey> links,
            LayoutElement root, string sheetName)
        {
            var drafts = new List<EdgeDraft>();
            var linkedTargets = new HashSet<PortKey>(links.Values);
            foreach (var element in elements)
            {
                switch (element.Kind)
                {
                    case ElementKind.SwitchOut:
                        for (var k = 0; k < element.Branches.Count; k++)
                        {
                            var draft = new EdgeDraft
                            {
                                Name = element.Name + ".Q" + k.ToString(CultureInfo.InvariantCulture),
                                Start = GlobalPort(element, "I0"),
                                StartSwitch = element,
                                StartIndex = k
                            };
                            draft.Elements.Add(element.Name);
                            draft.Add(element.Branches[k].Segments(element.Name, false), element, k);
                            Follow(draft, new PortKey(element, "Q" + k.ToString(CultureInfo.InvariantCulture)), links,
                                elements.Count, null);
                            drafts.Add(draft);
                        }
                        break;
                    case ElementKind.SwitchIn:
                    {
                        var draft = new EdgeDraft
                        {
                            Name = element.Name + ".Q0",
                            Start = GlobalPort(element, "Q0"),
                            StartSwitch = element,
                            StartIndex = 0
                        };
                        draft.Elements.Add(element.Name);
                        Follow(draft, new PortKey(element, "Q0"), links, elements.Count, null);
                        drafts.Add(draft);
                        break;
                    }
                    case ElementKind.Transfer:
                        for (var k = 0; k < element.PositionLabels.Count; k++)
                        {
                            var entryPort = EntryPortOf(element, k);
                            var draft = new EdgeDraft
                            {
                                Name = element.Name + ".P" + k.ToString(CultureInfo.InvariantCulture),
                                Start = GlobalPort(element, entryPort),
                                StartSwitch = element,
                                StartIndex = k
                            };
                            draft.Elements.Add(element.Name);
                            draft.Add(new[] { TrackSegmentDefinition.Straight(element.Name, element.TransferLengthMeters) },
                                element, 0);
                            Follow(draft, new PortKey(element, "Q" + entryPort.Substring(1)), links, elements.Count, null);
                            drafts.Add(draft);
                        }
                        break;
                    default:
                        if (!linkedTargets.Contains(new PortKey(element, "I0")))
                        {
                            element.Used = true;
                            var draft = new EdgeDraft { Name = element.Name, FirstPassName = element.Name, Start = GlobalPort(element, "I0") };
                            draft.Elements.Add(element.Name);
                            draft.Add(element.Branches[0].Segments(element.Name, false), element, 0);
                            Follow(draft, new PortKey(element, "Q0"), links, elements.Count, null);
                            drafts.Add(draft);
                        }
                        break;
                }
            }

            if (drafts.Count == 0)
            {
                root.Used = true;
                var draft = new EdgeDraft { Name = root.Name, Start = GlobalPort(root, "I0") };
                draft.Elements.Add(root.Name);
                draft.Add(root.Branches[0].Segments(root.Name, false), root, 0);
                Follow(draft, new PortKey(root, "Q0"), links, elements.Count, root);
                if (!draft.IsRing)
                    throw new InvalidDataException($"Sheet '{sheetName}': the track from {root.Name} neither closes nor reaches a switch.");
                drafts.Add(draft);
            }

            foreach (var element in elements)
            {
                if ((element.Kind == ElementKind.Track || element.Kind == ElementKind.Curve) && !element.Used)
                    throw new InvalidDataException(
                        $"Sheet '{sheetName}' row {element.Row}: {element.Name} is not on any route " +
                        "(it cannot be reached from a switch or a free track end).");
            }
            return drafts;
        }

        /// <summary>The input port name of transfer position <paramref name="position"/>.</summary>
        private static string EntryPortOf(LayoutElement element, int position)
        {
            foreach (var pair in element.PortIndex)
            {
                if (pair.Value == position && pair.Key.StartsWith("I", StringComparison.Ordinal))
                    return pair.Key;
            }
            throw new InvalidDataException($"{element.Name}: no port for position {position}.");
        }

        private static void Follow(EdgeDraft draft, PortKey output, Dictionary<PortKey, PortKey> links, int limit,
            LayoutElement ringRoot)
        {
            var current = output;
            for (var guard = 0; guard <= limit + 2; guard++)
            {
                if (!links.TryGetValue(current, out var target))
                    return;

                var element = target.Element;
                if (ringRoot != null && element == ringRoot)
                {
                    draft.IsRing = true;
                    return;
                }

                switch (element.Kind)
                {
                    case ElementKind.SwitchOut:
                    case ElementKind.Transfer:
                        draft.EndSwitch = element;
                        draft.EndPort = target.Port;
                        return;
                    case ElementKind.SwitchIn:
                    {
                        var branch = BranchOf(element, target.Port);
                        draft.Add(element.Branches[branch].Segments(element.Name, true), element, branch);
                        draft.Elements.Add(element.Name);
                        draft.EndSwitch = element;
                        draft.EndPort = target.Port;
                        draft.EndsOnStraightInput = element.Branches[branch].IsStraight;
                        return;
                    }
                    default:
                        element.Used = true;
                        draft.Elements.Add(element.Name);
                        if (draft.FirstPassName == null)
                            draft.FirstPassName = element.Name;
                        draft.Add(element.Branches[0].Segments(element.Name, false), element, 0);
                        current = new PortKey(element, "Q0");
                        break;
                }
            }
            throw new InvalidDataException($"The route starting at {draft.Name} loops without reaching a switch.");
        }

        private static TrackNetwork AssembleNetwork(List<EdgeDraft> drafts, List<LayoutElement> elements,
            LayoutElement root, string sheetName)
        {
            var main = drafts.FindIndex(draft => draft.Elements.Contains(root.Name));
            if (main > 0)
            {
                var draft = drafts[main];
                drafts.RemoveAt(main);
                drafts.Insert(0, draft);
            }

            var nodes = new List<TrackNode>();
            foreach (var element in elements)
            {
                if (element.Kind != ElementKind.SwitchOut && element.Kind != ElementKind.SwitchIn &&
                    element.Kind != ElementKind.Transfer)
                    continue;
                var kind = element.Kind == ElementKind.SwitchOut ? TrackNodeKind.Split
                    : element.Kind == ElementKind.SwitchIn ? TrackNodeKind.Merge
                    : TrackNodeKind.Transfer;
                var position = element.Kind == ElementKind.Transfer
                    ? element.Origin.Position + Rotate(element.NodeLocalPosition, element.Origin.Heading)
                    : GlobalPort(element, kind == TrackNodeKind.Split ? "I0" : "Q0").Position;
                element.Node = new TrackNode(nodes.Count, element.Name, kind, position, Mathf.Max(1f, element.ZoneMeters));
                nodes.Add(element.Node);
            }

            var edges = new List<TrackEdge>();
            foreach (var draft in drafts)
            {
                var length = 0f;
                foreach (var segment in draft.Segments)
                    length += SegmentLength(segment);

                var settings = new TrackBuildSettings(length, draft.IsRing, 0.03f, 1f, Mathf.Max(0.1f, length), 2f);
                var result = TrackGeometryBuilder.Build(draft.Start.Position, draft.Start.Heading, draft.Segments, settings);
                if (!result.Report.IsValid)
                {
                    var messages = new List<string>();
                    foreach (var issue in result.Report.Issues)
                    {
                        if (issue.Severity == TrackIssueSeverity.Error)
                            messages.Add(issue.Message);
                    }
                    throw new InvalidDataException(
                        $"Sheet '{sheetName}': route {draft.Name} is invalid: {string.Join("; ", messages)}");
                }
                var edge = new TrackEdge(edges.Count, draft.FirstPassName ?? draft.Name, result.Path,
                    draft.IsRing && result.Path.IsClosed);
                edge.SetBarcodes(draft.BarcodeStarts.ToArray(), draft.BarcodeStops.ToArray());
                edges.Add(edge);
            }

            for (var i = 0; i < drafts.Count; i++)
            {
                var draft = drafts[i];
                var edge = edges[i];
                if (draft.EndSwitch == null)
                    continue;
                var node = draft.EndSwitch.Node;
                edge.EndNode = node;
                node.AddIn(edge, draft.EndSwitch.Kind == ElementKind.Transfer ? BranchOf(draft.EndSwitch, draft.EndPort) : 0);
                if (draft.EndSwitch.Kind == ElementKind.SwitchIn && draft.EndsOnStraightInput)
                    node.PriorityInIndex = node.InEdges.Count - 1;
            }

            // Outgoing edges are registered per node in port order (left to right / position order).
            foreach (var element in elements)
            {
                if (element.Node == null)
                    continue;
                var count = element.Kind == ElementKind.SwitchIn ? 1
                    : element.Kind == ElementKind.Transfer ? element.PositionLabels.Count
                    : element.Branches.Count;
                for (var k = 0; k < count; k++)
                {
                    for (var i = 0; i < drafts.Count; i++)
                    {
                        if (drafts[i].StartSwitch != element || drafts[i].StartIndex != k)
                            continue;
                        edges[i].StartNode = element.Node;
                        element.Node.AddOut(edges[i]);
                    }
                }
            }

            foreach (var element in elements)
            {
                var node = element.Node;
                if (node == null)
                    continue;
                if (node.Kind == TrackNodeKind.Split && node.InEdges.Count > 1)
                    throw new InvalidDataException($"Sheet '{sheetName}': switch {node.Name} has more than one incoming route.");

                if (node.Kind == TrackNodeKind.Split)
                {
                    var labels = new string[element.Branches.Count];
                    for (var k = 0; k < labels.Length; k++)
                        labels[k] = $"Q{k} {element.Branches[k].Kind}";
                    node.OutLabels = labels;
                    node.DefaultOutIndex = element.DefaultIndex;
                }
                else if (node.Kind == TrackNodeKind.Transfer)
                {
                    node.OutLabels = element.PositionLabels.ToArray();
                    node.DefaultOutIndex = element.DefaultIndex;
                    AssignCarry(element, node, drafts);
                }
                else
                {
                    node.OutLabels = new[] { "Q0" };
                }
            }

            return new TrackNetwork(edges, nodes);
        }

        /// <summary>
        /// A lift whose single entry track and single exit track are served at different positions carries each trolley from
        /// the entry position to the exit position.
        /// </summary>
        private static void AssignCarry(LayoutElement element, TrackNode node, List<EdgeDraft> drafts)
        {
            var entries = new HashSet<int>(node.InPositions);
            var exits = new List<int>();
            foreach (var draft in drafts)
            {
                if (draft.StartSwitch == element && (draft.Elements.Count > 1 || draft.EndSwitch != null || draft.IsRing))
                    exits.Add(draft.StartIndex);
            }
            if (entries.Count != 1 || exits.Count != 1 || !node.HasVerticalMovement)
                return;

            var entry = -1;
            foreach (var position in entries)
                entry = position;
            if (entry != exits[0])
                node.SetCarry(entry, exits[0]);
        }

        private static float Millimeters(string text, string column, string where)
        {
            // Some Layouter cells hold "x y z"; the first non-zero value is the one that applies.
            foreach (var token in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (TrackFileReader.TryParseNumber(token, out var value) && Mathf.Abs(value) > 0f)
                    return value * 0.001f;
            }
            throw new InvalidDataException($"{where}: {column} must be a non-zero number in mm (got '{text}').");
        }

        private static float Number(string text, string column, string where)
        {
            if (!TrackFileReader.TryParseNumber(text, out var value) || value <= 0f)
                throw new InvalidDataException($"{where}: {column} must be a number greater than zero (got '{text}').");
            return value;
        }

        private static Dictionary<string, int> HeaderColumns(Dictionary<int, string> row)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var cell in row)
            {
                var key = cell.Value.Trim().TrimStart('+').Trim().ToLower(CultureInfo.InvariantCulture);
                if (key.Length > 0 && !result.ContainsKey(key))
                    result[key] = cell.Key;
            }
            return result;
        }

        private static string Text(Dictionary<int, string> row, int column)
        {
            return row.TryGetValue(column, out var text) ? text.Trim() : string.Empty;
        }
    }
}
