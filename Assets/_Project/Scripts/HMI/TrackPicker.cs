using System.Collections.Generic;
using System.Globalization;
using IndustrialConveyor.Simulation.Core;
using IndustrialConveyor.Simulation.Movement;
using IndustrialConveyor.Simulation.Track;
using IndustrialConveyor.Simulation.TrackGenerator;
using UnityEngine;

namespace IndustrialConveyor.Simulation.HMI
{
    /// <summary>
    /// Inspects the rail with the mouse. Right Alt + left click marks the clicked point with a dot and shows its barcode;
    /// Right Alt + right click highlights the whole layout element (T, C, S, E...) under the cursor and shows its name and
    /// barcode range. Escape clears both.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrackPicker : MonoBehaviour
    {
        private const float SampleSpacingMeters = 0.5f;
        private const float PickRadiusPixels = 24f;
        private const float DotSizePixels = 16f;
        private const float DefaultRailHeightMeters = 8f;

        private struct Hit
        {
            public TrackEdge Edge;
            public float Meters;
            public int SegmentIndex;
            public Vector3 World;
        }

        private TrolleySimulationManager manager;
        private TrackVisualization visualization;
        private bool rightAltHeld;

        private bool hasDot;
        private Vector3 dotWorld;
        private string dotText;

        private GameObject highlightObject;
        private Mesh highlightMesh;
        private Material highlightMaterial;
        private string highlightText;

        private Texture2D dotTexture;
        private Texture2D panelTexture;
        private GUIStyle labelStyle;
        private GUIStyle panelStyle;

        private void Awake()
        {
            manager = GetComponent<TrolleySimulationManager>();
            visualization = FindAnyObjectByType<TrackVisualization>();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                rightAltHeld = false;
        }

        private void OnDisable()
        {
            ClearHighlight();
        }

        private void OnDestroy()
        {
            DestroyUnityObject(dotTexture);
            DestroyUnityObject(panelTexture);
        }

        private void OnGUI()
        {
            if (manager == null || manager.Network == null || Camera.main == null)
                return;

            HandleInput(Event.current);
            DrawOverlay();
        }

        private void HandleInput(Event current)
        {
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.RightAlt)
                rightAltHeld = true;
            else if (current.type == EventType.KeyUp && current.keyCode == KeyCode.RightAlt)
                rightAltHeld = false;
            else if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
                Clear();

            // AltGr (Right Alt on many keyboard layouts) is reported as Alt + Control.
            var altGr = current.alt && current.control;
            if (current.type != EventType.MouseDown || (current.button != 0 && current.button != 1) ||
                !(rightAltHeld || altGr))
                return;

            var screen = new Vector2(current.mousePosition.x, Screen.height - current.mousePosition.y);
            current.Use();
            var found = TryPick(screen, out var hit);
            if (current.button == 0)
                ShowPoint(found, hit);
            else
                ShowElement(found, hit);
        }

        private void ShowPoint(bool found, Hit hit)
        {
            if (!found)
            {
                hasDot = false;
                dotText = null;
                return;
            }

            var network = manager.Network;
            var barcode = network.FormatBarcode(new TrackLocation(hit.Edge, hit.Meters));
            hasDot = true;
            dotWorld = hit.World;
            dotText = $"BARCODE {barcode}   ({hit.Edge.Path.Segments[hit.SegmentIndex].Label})";
        }

        private void ShowElement(bool found, Hit hit)
        {
            ClearHighlight();
            if (!found)
                return;

            var segments = hit.Edge.Path.Segments;
            var label = segments[hit.SegmentIndex].Label;
            var first = hit.SegmentIndex;
            var last = hit.SegmentIndex;
            while (first > 0 && segments[first - 1].Label == label)
                first--;
            while (last < segments.Count - 1 && segments[last + 1].Label == label)
                last++;

            var length = 0f;
            for (var i = first; i <= last; i++)
                length += segments[i].LengthMeters;

            string codes;
            if (hit.Edge.TryGetSegmentBarcodeRange(first, out var start, out _) &&
                hit.Edge.TryGetSegmentBarcodeRange(last, out _, out var stop))
            {
                codes = $"barcode {start} - {stop}";
            }
            else
            {
                var network = manager.Network;
                var begin = network.FormatBarcode(new TrackLocation(hit.Edge, segments[first].StartDistanceMeters));
                var end = network.FormatBarcode(new TrackLocation(hit.Edge, segments[last].StartDistanceMeters + segments[last].LengthMeters));
                codes = $"barcode {begin} - {end}";
            }

            highlightText = $"ELEMENT {label}   {codes}   {length:F3} m";
            BuildHighlight(hit.Edge, first, last);
        }

        private void Clear()
        {
            hasDot = false;
            dotText = null;
            ClearHighlight();
        }

        private float RailHeight => visualization != null ? visualization.RailHeightMeters : DefaultRailHeightMeters;

        private Vector3 ToWorld(Vector3 local)
        {
            return visualization != null ? visualization.transform.TransformPoint(local) : local;
        }

        /// <summary>
        /// The rail point at a distance along an edge, in track space. The platform of a lift is drawn at its current height,
        /// and the other positions of the lift have no rail of their own, so they cannot be picked.
        /// </summary>
        private bool TryRailPoint(TrackEdge edge, float meters, out Vector3 local)
        {
            local = edge.SampleAt(meters).Position + Vector3.up * RailHeight;
            var node = edge.StartNode;
            var segments = edge.Path.Segments;
            if (node != null && node.HasVerticalMovement && segments.Count > 0 && meters <= segments[0].LengthMeters &&
                string.Equals(segments[0].Label, node.Name, System.StringComparison.OrdinalIgnoreCase))
            {
                if (edge != node.OutEdges[0])
                    return false;
                local += Vector3.up * (node.LiftHeightMeters - node.PositionHeightMeters(0));
            }
            return true;
        }

        private static int FindSegment(TrackEdge edge, float meters)
        {
            var segments = edge.Path.Segments;
            for (var i = 0; i < segments.Count; i++)
            {
                if (meters <= segments[i].StartDistanceMeters + segments[i].LengthMeters)
                    return i;
            }
            return segments.Count - 1;
        }

        private bool TryPick(Vector2 mouse, out Hit hit)
        {
            hit = default;
            var camera = Camera.main;
            var best = PickRadiusPixels;
            var found = false;
            foreach (var edge in manager.Network.Edges)
            {
                var length = edge.LengthMeters;
                if (length <= 0f)
                    continue;
                var count = Mathf.Max(1, Mathf.CeilToInt(length / SampleSpacingMeters));
                var previousValid = false;
                var previousScreen = Vector2.zero;
                var previousMeters = 0f;
                var previousWorld = Vector3.zero;
                for (var i = 0; i <= count; i++)
                {
                    var meters = length * i / count;
                    if (!TryRailPoint(edge, meters, out var local))
                    {
                        previousValid = false;
                        continue;
                    }

                    var world = ToWorld(local);
                    var projected = camera.WorldToScreenPoint(world);
                    var screen = new Vector2(projected.x, projected.y);
                    var inFront = camera.orthographic || projected.z > 0f;
                    if (previousValid && inFront)
                    {
                        var t = ClosestOnSegment(mouse, previousScreen, screen);
                        var distance = Vector2.Distance(mouse, Vector2.Lerp(previousScreen, screen, t));
                        if (distance < best)
                        {
                            best = distance;
                            var pickedMeters = Mathf.Lerp(previousMeters, meters, t);
                            hit = new Hit
                            {
                                Edge = edge,
                                Meters = pickedMeters,
                                SegmentIndex = FindSegment(edge, pickedMeters),
                                World = Vector3.Lerp(previousWorld, world, t)
                            };
                            found = true;
                        }
                    }
                    previousValid = inFront;
                    previousScreen = screen;
                    previousMeters = meters;
                    previousWorld = world;
                }
            }
            return found;
        }

        private static float ClosestOnSegment(Vector2 point, Vector2 from, Vector2 to)
        {
            var segment = to - from;
            var squared = segment.sqrMagnitude;
            return squared < 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(point - from, segment) / squared);
        }

        private void BuildHighlight(TrackEdge edge, int firstSegment, int lastSegment)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var segments = edge.Path.Segments;
            for (var index = firstSegment; index <= lastSegment; index++)
            {
                var segment = segments[index];
                var steps = Mathf.Max(1, Mathf.CeilToInt(segment.LengthMeters / SampleSpacingMeters));
                var previous = segment.SampleAt(0f);
                for (var step = 1; step <= steps; step++)
                {
                    var current = segment.SampleAt(segment.LengthMeters * step / steps);
                    AddSection(previous, current, vertices, triangles);
                    previous = current;
                }
            }
            if (vertices.Count == 0)
                return;

            highlightMesh = new Mesh { name = "Track highlight", hideFlags = HideFlags.DontSave };
            highlightMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            highlightMesh.SetVertices(vertices);
            highlightMesh.SetTriangles(triangles, 0);
            highlightMesh.RecalculateNormals();
            highlightMesh.RecalculateBounds();

            var shader = ConveyorShaders.Lit ?? Shader.Find("Sprites/Default");
            if (shader == null)
                return;
            highlightMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            var color = new Color(1f, 0.85f, 0.1f);
            if (highlightMaterial.HasProperty("_BaseColor"))
                highlightMaterial.SetColor("_BaseColor", color);
            if (highlightMaterial.HasProperty("_Color"))
                highlightMaterial.SetColor("_Color", color);
            if (highlightMaterial.HasProperty("_EmissionColor"))
            {
                highlightMaterial.EnableKeyword("_EMISSION");
                highlightMaterial.SetColor("_EmissionColor", color * 1.2f);
            }

            highlightObject = new GameObject("Track highlight", typeof(MeshFilter), typeof(MeshRenderer))
            {
                hideFlags = HideFlags.DontSave
            };
            if (visualization != null)
                highlightObject.transform.SetParent(visualization.transform, false);
            highlightObject.GetComponent<MeshFilter>().sharedMesh = highlightMesh;
            highlightObject.GetComponent<MeshRenderer>().sharedMaterial = highlightMaterial;
        }

        // A box slightly bigger than the rail, so the highlight wraps it.
        private void AddSection(TrackSample from, TrackSample to, List<Vector3> vertices, List<int> triangles)
        {
            const float halfWidth = 0.3f;
            const float halfHeight = 0.25f;
            var lift = Vector3.up * RailHeight;
            var start = AddRing(from.Position + lift, from.Right, halfWidth, halfHeight, vertices);
            var end = AddRing(to.Position + lift, to.Right, halfWidth, halfHeight, vertices);
            AddQuad(start[0], start[1], end[1], end[0], triangles);
            AddQuad(start[1], start[2], end[2], end[1], triangles);
            AddQuad(start[2], start[3], end[3], end[2], triangles);
            AddQuad(start[3], start[0], end[0], end[3], triangles);
        }

        private static int[] AddRing(Vector3 center, Vector3 right, float halfWidth, float halfHeight, List<Vector3> vertices)
        {
            var first = vertices.Count;
            vertices.Add(center - right * halfWidth - Vector3.up * halfHeight);
            vertices.Add(center + right * halfWidth - Vector3.up * halfHeight);
            vertices.Add(center + right * halfWidth + Vector3.up * halfHeight);
            vertices.Add(center - right * halfWidth + Vector3.up * halfHeight);
            return new[] { first, first + 1, first + 2, first + 3 };
        }

        private static void AddQuad(int a, int b, int c, int d, List<int> triangles)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(d);
        }

        private void ClearHighlight()
        {
            highlightText = null;
            DestroyUnityObject(highlightObject);
            DestroyUnityObject(highlightMesh);
            DestroyUnityObject(highlightMaterial);
            highlightObject = null;
            highlightMesh = null;
            highlightMaterial = null;
        }

        private static void DestroyUnityObject(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Destroy(value);
            else
                DestroyImmediate(value);
        }

        private void DrawOverlay()
        {
            if (!hasDot && highlightText == null)
                return;
            EnsureStyles();

            var previousColor = GUI.color;
            if (hasDot)
            {
                var camera = Camera.main;
                var projected = camera.WorldToScreenPoint(dotWorld);
                if (camera.orthographic || projected.z > 0f)
                {
                    var center = new Vector2(projected.x, Screen.height - projected.y);
                    GUI.DrawTexture(new Rect(center.x - DotSizePixels * 0.5f, center.y - DotSizePixels * 0.5f,
                        DotSizePixels, DotSizePixels), dotTexture);
                    var size = labelStyle.CalcSize(new GUIContent(dotText));
                    var rect = new Rect(center.x + DotSizePixels * 0.6f, center.y - size.y - 4f, size.x + 12f, size.y + 4f);
                    GUI.color = new Color(0f, 0f, 0f, 0.8f);
                    GUI.DrawTexture(rect, Texture2D.whiteTexture);
                    GUI.color = previousColor;
                    GUI.Label(rect, dotText, labelStyle);
                }
            }

            var lines = new List<string>();
            if (hasDot)
                lines.Add(dotText);
            if (highlightText != null)
                lines.Add(highlightText);
            lines.Add("Esc clears");
            var text = string.Join("\n", lines);
            var panelSize = panelStyle.CalcSize(new GUIContent(text));
            var panelRect = new Rect((Screen.width - panelSize.x) * 0.5f, Screen.height - panelSize.y - 16f,
                panelSize.x, panelSize.y);
            GUI.Box(panelRect, text, panelStyle);
            GUI.color = previousColor;
        }

        private void EnsureStyles()
        {
            if (dotTexture == null)
                dotTexture = CreateDotTexture();
            if (panelTexture == null)
                panelTexture = CreateSolid(new Color(0.035f, 0.055f, 0.065f, 0.92f));
            if (labelStyle != null && panelStyle != null)
                return;

            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(6, 6, 2, 2)
            };
            labelStyle.normal.textColor = new Color(1f, 0.85f, 0.1f);

            panelStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(14, 14, 8, 8)
            };
            panelStyle.normal.background = panelTexture;
            panelStyle.normal.textColor = Color.white;
        }

        private static Texture2D CreateSolid(Color color)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private static Texture2D CreateDotTexture()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear
            };
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                    var edge = Mathf.Clamp01(center - distance + 0.5f);
                    var inner = distance < center - 5f;
                    var color = inner ? new Color(0.95f, 0.15f, 0.1f, 1f) : Color.white;
                    color.a = edge;
                    texture.SetPixel(x, y, color);
                }
            }
            texture.Apply();
            return texture;
        }
    }
}
