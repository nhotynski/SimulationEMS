using System.Collections.Generic;
using IndustrialConveyor.Simulation.Core;
using IndustrialConveyor.Simulation.Movement;
using IndustrialConveyor.Simulation.Track;
using UnityEngine;

namespace IndustrialConveyor.Simulation.TrackGenerator
{
    /// <summary>Builds a separate rendered rail and support mesh from mathematical track geometry.</summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class TrackVisualization : MonoBehaviour
    {
        private sealed class LiftPlatformVisual
        {
            public TrackNode Node;
            public GameObject GameObject;
            public Mesh Mesh;
            public float BaseHeight;
        }

        /// <summary>The movable rail piece of a switch: it takes the shape of the selected position and slides between positions.</summary>
        private sealed class SwitchPiece
        {
            public TrackNode Node;
            public bool IsMerge;
            public float Length;
            public GameObject GameObject;
            public Mesh Mesh;
            public Vector3[][] Points;
            public Vector3[][] Rights;
            public Vector3[] Centers;
            public Vector3[] Vertices;
            public int DrawnFrom = -1;
            public int DrawnTo = -1;
            public float DrawnProgress = -1f;
            public int VisualFrom;
            public int VisualTo;
            public float VisualProgress = 1f;
        }

        private const float MaximumSwitchPieceMeters = 1f;
        private const int SwitchPieceSamples = 4;

        [SerializeField] private TrackConfiguration configuration;
        [SerializeField, Min(0.1f)] private float railHeightMeters = 8f;
        [SerializeField, Min(0.01f)] private float railWidthMeters = 0.3f;
        [SerializeField, Min(0.01f)] private float railThicknessMeters = 0.2f;
        [SerializeField, Min(0.1f)] private float railSampleSpacingMeters = 1f;
        [SerializeField, Min(0.1f)] private float supportSpacingMeters = 10f;
        [SerializeField, Min(0.01f)] private float supportWidthMeters = 0.12f;
        [SerializeField, Min(0.01f)] private float supportDepthMeters = 0.12f;
        [SerializeField, Min(0.1f)] private float supportSpanMeters = 1.8f;
        [SerializeField, Min(0f)] private float floorMarginMeters = 2000f;
        [SerializeField] private Material railMaterial;
        [SerializeField] private Color railColor = new Color(0.38f, 0.42f, 0.46f);
        [SerializeField] private Color supportColor = new Color(0.22f, 0.27f, 0.3f);
        [SerializeField] private Color floorColor = new Color(0.58f, 0.6f, 0.57f);

        private Mesh generatedMesh;
        private Material generatedRailMaterial;
        private Material generatedSupportMaterial;
        private Material generatedFloorMaterial;
        private readonly List<LiftPlatformVisual> liftPlatforms = new List<LiftPlatformVisual>();
        private readonly List<SwitchPiece> switchPieces = new List<SwitchPiece>();
        private readonly Dictionary<TrackEdge, float> pieceStartMeters = new Dictionary<TrackEdge, float>();
        private readonly Dictionary<TrackEdge, float> pieceEndMeters = new Dictionary<TrackEdge, float>();
        private TrolleySimulationManager simulationManager;

        /// <summary>Gets the assigned source-of-truth track definition.</summary>
        public TrackConfiguration Configuration => configuration;

        /// <summary>Gets the height of the rail above the mathematical track in meters.</summary>
        public float RailHeightMeters => railHeightMeters;

        /// <summary>Gets the track network the mesh was built from (null when nothing can be drawn).</summary>
        public TrackNetwork Network { get; private set; }

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled)
                Rebuild();
        }

        private void OnDisable()
        {
            DestroyGeneratedAssets();
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            // The platform follows the lift height the simulation computes, so carried trolleys ride on it.
            foreach (var platform in liftPlatforms)
            {
                platform.GameObject.transform.localPosition =
                    Vector3.up * (platform.Node.LiftHeightMeters - platform.BaseHeight);
            }

            foreach (var piece in switchPieces)
                UpdateSwitchPiece(piece, Time.deltaTime);
        }

        private void UpdateSwitchPiece(SwitchPiece piece, float deltaTimeSeconds)
        {
            int from;
            int to;
            float progress;
            if (!piece.IsMerge)
            {
                var node = piece.Node;
                from = node.IsSwitchMoving ? node.MoveFromIndex : node.SelectedOutIndex;
                to = node.IsSwitchMoving ? node.MoveToIndex : node.SelectedOutIndex;
                progress = node.IsSwitchMoving ? Smooth(node.MoveProgress) : 1f;
            }
            else
            {
                // A merge has no stored position: its piece follows the input that has the right of way.
                var target = MergeTargetInput(piece);
                if (target != piece.VisualTo)
                {
                    piece.VisualFrom = piece.VisualTo;
                    piece.VisualTo = target;
                    piece.VisualProgress = 0f;
                }
                piece.VisualProgress = Mathf.Min(1f, piece.VisualProgress + deltaTimeSeconds / TrackNode.SwitchMoveSeconds);
                from = piece.VisualFrom;
                to = piece.VisualTo;
                progress = Smooth(piece.VisualProgress);
            }

            if (from == piece.DrawnFrom && to == piece.DrawnTo && Mathf.Approximately(progress, piece.DrawnProgress))
                return;
            PoseSwitchPiece(piece, from, to, progress);
        }

        private int MergeTargetInput(SwitchPiece piece)
        {
            var node = piece.Node;
            if (node.ManualInIndex >= 0)
                return node.ManualInIndex;
            if (simulationManager == null)
                simulationManager = FindAnyObjectByType<TrolleySimulationManager>();
            var holder = simulationManager != null && simulationManager.Traffic != null
                ? simulationManager.Traffic.GetMergeRightOfWay(node)
                : null;
            for (var i = 0; i < node.InEdges.Count; i++)
            {
                if (node.InEdges[i] == holder)
                    return i;
            }
            return piece.VisualTo;
        }

        private static float Smooth(float value)
        {
            value = Mathf.Clamp01(value);
            return value * value * (3f - 2f * value);
        }

        /// <summary>Rebuilds visual geometry without changing the source configuration.</summary>
        public void Rebuild()
        {
            DestroyGeneratedAssets();
            Network = TrackSource.ResolveNetwork(configuration, requireValidLoop: false);
            if (Network == null)
                return;

            PlanSwitchPieces();
            generatedMesh = BuildMesh();
            GetComponent<MeshFilter>().sharedMesh = generatedMesh;

            var renderer = GetComponent<MeshRenderer>();
            CreateMaterials();
            renderer.sharedMaterials = new[] { generatedRailMaterial, generatedSupportMaterial, generatedFloorMaterial };
            CreateLiftPlatforms();
            CreateSwitchPieces();
        }

        // Finds the switches that get a movable rail piece and the first/last meters of their edges the piece replaces.
        private void PlanSwitchPieces()
        {
            switchPieces.Clear();
            pieceStartMeters.Clear();
            pieceEndMeters.Clear();
            foreach (var node in Network.Nodes)
            {
                if (node.Kind == TrackNodeKind.Merge)
                {
                    if (node.InEdges.Count < 2)
                        continue;
                    var length = float.PositiveInfinity;
                    foreach (var edge in node.InEdges)
                        length = Mathf.Min(length, EdgeEndSegmentLength(edge, node));
                    length = Mathf.Min(length, MaximumSwitchPieceMeters);
                    if (length < 0.05f)
                        continue;
                    foreach (var edge in node.InEdges)
                        pieceEndMeters[edge] = Mathf.Max(length, pieceEndMeters.TryGetValue(edge, out var known) ? known : 0f);
                    switchPieces.Add(new SwitchPiece { Node = node, IsMerge = true, Length = length });
                }
                else if (node.Kind == TrackNodeKind.Split || !node.HasVerticalMovement)
                {
                    if (node.OutEdges.Count < 2)
                        continue;
                    var length = float.PositiveInfinity;
                    foreach (var edge in node.OutEdges)
                        length = Mathf.Min(length, EdgeStartSegmentLength(edge, node));
                    if (node.Kind == TrackNodeKind.Split)
                        length = Mathf.Min(length, MaximumSwitchPieceMeters);
                    if (length < 0.05f || float.IsInfinity(length))
                        continue;
                    foreach (var edge in node.OutEdges)
                        pieceStartMeters[edge] = Mathf.Max(length, pieceStartMeters.TryGetValue(edge, out var known) ? known : 0f);
                    switchPieces.Add(new SwitchPiece { Node = node, Length = length });
                }
            }
        }

        private static float EdgeStartSegmentLength(TrackEdge edge, TrackNode node)
        {
            var segments = edge.Path.Segments;
            return segments.Count > 0 && string.Equals(segments[0].Label, node.Name, System.StringComparison.OrdinalIgnoreCase)
                ? segments[0].LengthMeters
                : 0f;
        }

        private static float EdgeEndSegmentLength(TrackEdge edge, TrackNode node)
        {
            var segments = edge.Path.Segments;
            return segments.Count > 0 &&
                   string.Equals(segments[segments.Count - 1].Label, node.Name, System.StringComparison.OrdinalIgnoreCase)
                ? segments[segments.Count - 1].LengthMeters
                : 0f;
        }

        private Mesh BuildMesh()
        {
            var vertices = new List<Vector3>();
            var railTriangles = new List<int>();
            var supportTriangles = new List<int>();
            var floorTriangles = new List<int>();

            foreach (var edge in Network.Edges)
            {
                var renderablePath = edge.Path;
                var liftNode = edge.StartNode != null && edge.StartNode.HasVerticalMovement
                    ? edge.StartNode
                    : null;
                pieceStartMeters.TryGetValue(edge, out var skipStart);
                pieceEndMeters.TryGetValue(edge, out var skipEnd);
                var edgeLength = renderablePath.TotalLengthMeters;
                foreach (var segment in renderablePath.Segments)
                {
                    if (liftNode != null && segment.StartDistanceMeters < 0.001f &&
                        string.Equals(segment.Label, liftNode.Name, System.StringComparison.OrdinalIgnoreCase))
                        continue;

                    // The movable piece of a switch is drawn separately, so its meters are left out of the fixed rail.
                    var rangeStart = Mathf.Max(0f, skipStart - segment.StartDistanceMeters);
                    var rangeEnd = Mathf.Min(segment.LengthMeters, edgeLength - skipEnd - segment.StartDistanceMeters);
                    if (rangeEnd - rangeStart < 0.001f)
                        continue;

                    var steps = Mathf.Max(1, Mathf.CeilToInt((rangeEnd - rangeStart) / Mathf.Max(0.1f, railSampleSpacingMeters)));
                    var previous = segment.SampleAt(rangeStart);
                    for (var step = 1; step <= steps; step++)
                    {
                        var current = segment.SampleAt(rangeStart + (rangeEnd - rangeStart) * step / steps);
                        AddRailSection(previous, current, vertices, railTriangles);
                        previous = current;
                    }
                }

                if (renderablePath.TotalLengthMeters <= 0f)
                    continue;
                var supportCount = Mathf.FloorToInt(renderablePath.TotalLengthMeters / Mathf.Max(0.1f, supportSpacingMeters));
                for (var i = 0; i <= supportCount; i++)
                {
                    var distance = Mathf.Min(i * supportSpacingMeters, renderablePath.TotalLengthMeters);
                    if (liftNode != null && distance <= liftNode.ZoneMeters + 0.01f)
                        continue;
                    AddSupport(renderablePath.SampleAtDistance(distance), vertices, supportTriangles);
                }
                if (supportCount == 0 || supportCount * supportSpacingMeters < renderablePath.TotalLengthMeters - 0.01f)
                {
                    if (liftNode == null || renderablePath.TotalLengthMeters > liftNode.ZoneMeters + 0.01f)
                        AddSupport(renderablePath.SampleAtDistance(renderablePath.TotalLengthMeters), vertices, supportTriangles);
                }
            }

            AddFloor(Network, vertices, floorTriangles);

            var mesh = new Mesh { name = "Generated Overhead Track", hideFlags = HideFlags.DontSave };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            var textureCoordinates = new List<Vector2>(vertices.Count);
            foreach (var vertex in vertices)
                textureCoordinates.Add(new Vector2(vertex.x / 10f, vertex.z / 10f));
            mesh.SetUVs(0, textureCoordinates);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(railTriangles, 0);
            mesh.SetTriangles(supportTriangles, 1);
            mesh.SetTriangles(floorTriangles, 2);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CreateSwitchPieces()
        {
            if (generatedRailMaterial == null)
                return;

            var lift = Vector3.up * railHeightMeters;
            foreach (var piece in switchPieces)
            {
                var edges = piece.IsMerge ? piece.Node.InEdges : piece.Node.OutEdges;
                var positions = edges.Count;
                piece.Points = new Vector3[positions][];
                piece.Rights = new Vector3[positions][];
                piece.Centers = new Vector3[positions];
                for (var k = 0; k < positions; k++)
                {
                    var edge = edges[k];
                    piece.Points[k] = new Vector3[SwitchPieceSamples + 1];
                    piece.Rights[k] = new Vector3[SwitchPieceSamples + 1];
                    var center = Vector3.zero;
                    for (var i = 0; i <= SwitchPieceSamples; i++)
                    {
                        var along = piece.Length * i / SwitchPieceSamples;
                        var meters = piece.IsMerge ? edge.LengthMeters - piece.Length + along : along;
                        var sample = edge.SampleAt(meters);
                        piece.Points[k][i] = sample.Position + lift;
                        piece.Rights[k][i] = sample.Right;
                        center += piece.Points[k][i];
                    }
                    piece.Centers[k] = center / (SwitchPieceSamples + 1);
                }

                piece.Vertices = new Vector3[(SwitchPieceSamples + 1) * 4];
                var triangles = new List<int>();
                for (var i = 0; i < SwitchPieceSamples; i++)
                {
                    var start = i * 4;
                    var end = (i + 1) * 4;
                    for (var side = 0; side < 4; side++)
                    {
                        var next = (side + 1) % 4;
                        AddQuad(start + side, start + next, end + next, end + side, triangles);
                    }
                }

                piece.Mesh = new Mesh { name = "Generated switch " + piece.Node.Name, hideFlags = HideFlags.DontSave };
                piece.Mesh.MarkDynamic();
                piece.Mesh.vertices = piece.Vertices;
                piece.Mesh.SetTriangles(triangles, 0);
                piece.GameObject = new GameObject("Movable switch " + piece.Node.Name, typeof(MeshFilter), typeof(MeshRenderer))
                {
                    hideFlags = HideFlags.DontSave
                };
                piece.GameObject.transform.SetParent(transform, false);
                piece.GameObject.GetComponent<MeshFilter>().sharedMesh = piece.Mesh;
                piece.GameObject.GetComponent<MeshRenderer>().sharedMaterial = generatedRailMaterial;

                if (piece.IsMerge)
                {
                    piece.VisualTo = Mathf.Clamp(piece.Node.PriorityInIndex, 0, positions - 1);
                    piece.VisualFrom = piece.VisualTo;
                    piece.VisualProgress = 1f;
                    PoseSwitchPiece(piece, piece.VisualFrom, piece.VisualTo, 1f);
                }
                else
                {
                    var selected = Mathf.Clamp(piece.Node.SelectedOutIndex, 0, positions - 1);
                    PoseSwitchPiece(piece, selected, selected, 1f);
                }
            }
        }

        // Every point of the piece slides from its place in position <from> to its place in position <to>: the piece
        // centers travel in a straight line and the shape around the center turns from one alignment to the other.
        private void PoseSwitchPiece(SwitchPiece piece, int from, int to, float progress)
        {
            var center = Vector3.Lerp(piece.Centers[from], piece.Centers[to], progress);
            var halfWidth = railWidthMeters * 0.5f;
            var halfHeight = railThicknessMeters * 0.5f;
            for (var i = 0; i <= SwitchPieceSamples; i++)
            {
                var point = center + Blend(piece.Points[from][i] - piece.Centers[from],
                    piece.Points[to][i] - piece.Centers[to], progress);
                var right = Blend(piece.Rights[from][i], piece.Rights[to][i], progress).normalized;
                if (right.sqrMagnitude < 0.5f)
                    right = piece.Rights[from][i];
                var first = i * 4;
                piece.Vertices[first] = point - right * halfWidth - Vector3.up * halfHeight;
                piece.Vertices[first + 1] = point + right * halfWidth - Vector3.up * halfHeight;
                piece.Vertices[first + 2] = point + right * halfWidth + Vector3.up * halfHeight;
                piece.Vertices[first + 3] = point - right * halfWidth + Vector3.up * halfHeight;
            }

            piece.Mesh.vertices = piece.Vertices;
            piece.Mesh.RecalculateNormals();
            piece.Mesh.RecalculateBounds();
            piece.DrawnFrom = from;
            piece.DrawnTo = to;
            piece.DrawnProgress = progress;
        }

        private static Vector3 Blend(Vector3 from, Vector3 to, float progress)
        {
            if (from.sqrMagnitude < 0.000001f || to.sqrMagnitude < 0.000001f)
                return Vector3.Lerp(from, to, progress);
            return Vector3.Slerp(from, to, progress);
        }

        private void CreateLiftPlatforms()
        {
            if (generatedRailMaterial == null)
                return;

            foreach (var node in Network.Nodes)
            {
                if (!node.HasVerticalMovement || node.OutEdges.Count == 0)
                    continue;

                var baseEdge = node.OutEdges[0];
                var baseHeight = baseEdge.SampleAt(0f).Position.y;
                var mesh = BuildLiftPlatformMesh(baseEdge, node.ZoneMeters);
                var platformObject = new GameObject("Animated lift " + node.Name, typeof(MeshFilter), typeof(MeshRenderer))
                {
                    hideFlags = HideFlags.DontSave
                };
                platformObject.transform.SetParent(transform, false);
                platformObject.GetComponent<MeshFilter>().sharedMesh = mesh;
                platformObject.GetComponent<MeshRenderer>().sharedMaterial = generatedRailMaterial;

                platformObject.transform.localPosition = Vector3.up * (node.LiftHeightMeters - baseHeight);
                liftPlatforms.Add(new LiftPlatformVisual
                {
                    Node = node,
                    GameObject = platformObject,
                    Mesh = mesh,
                    BaseHeight = baseHeight
                });
            }
        }

        private Mesh BuildLiftPlatformMesh(TrackEdge edge, float lengthMeters)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var length = Mathf.Min(lengthMeters, edge.LengthMeters);
            var steps = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(0.1f, railSampleSpacingMeters)));
            var previous = edge.SampleAt(0f);
            for (var step = 1; step <= steps; step++)
            {
                var current = edge.SampleAt(length * step / steps);
                AddRailSection(previous, current, vertices, triangles);
                previous = current;
            }

            var mesh = new Mesh { name = "Generated Lift Track " + edge.Name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void AddFloor(TrackNetwork network, List<Vector3> vertices, List<int> triangles)
        {
            if (network.TotalLengthMeters <= 0f)
                return;

            var minimumX = network.BoundsMinimum.x - floorMarginMeters;
            var maximumX = network.BoundsMaximum.x + floorMarginMeters;
            var minimumZ = network.BoundsMinimum.z - floorMarginMeters;
            var maximumZ = network.BoundsMaximum.z + floorMarginMeters;

            var firstVertex = vertices.Count;
            const float floorHeight = -0.05f;
            vertices.Add(new Vector3(minimumX, floorHeight, minimumZ));
            vertices.Add(new Vector3(minimumX, floorHeight, maximumZ));
            vertices.Add(new Vector3(maximumX, floorHeight, maximumZ));
            vertices.Add(new Vector3(maximumX, floorHeight, minimumZ));
            triangles.Add(firstVertex);
            triangles.Add(firstVertex + 1);
            triangles.Add(firstVertex + 2);
            triangles.Add(firstVertex);
            triangles.Add(firstVertex + 2);
            triangles.Add(firstVertex + 3);
        }

        private void AddRailSection(TrackSample from, TrackSample to, List<Vector3> vertices, List<int> triangles)
        {
            var startCenter = from.Position + Vector3.up * railHeightMeters;
            var endCenter = to.Position + Vector3.up * railHeightMeters;
            var halfWidth = railWidthMeters * 0.5f;
            var halfHeight = railThicknessMeters * 0.5f;
            var start = AddSectionVertices(startCenter, from.Right, halfWidth, halfHeight, vertices);
            var end = AddSectionVertices(endCenter, to.Right, halfWidth, halfHeight, vertices);

            AddQuad(start[0], start[1], end[1], end[0], triangles);
            AddQuad(start[1], start[2], end[2], end[1], triangles);
            AddQuad(start[2], start[3], end[3], end[2], triangles);
            AddQuad(start[3], start[0], end[0], end[3], triangles);
        }

        private int[] AddSectionVertices(Vector3 center, Vector3 right, float halfWidth, float halfHeight,
            List<Vector3> vertices)
        {
            var first = vertices.Count;
            vertices.Add(center - right * halfWidth - Vector3.up * halfHeight);
            vertices.Add(center + right * halfWidth - Vector3.up * halfHeight);
            vertices.Add(center + right * halfWidth + Vector3.up * halfHeight);
            vertices.Add(center - right * halfWidth + Vector3.up * halfHeight);
            return new[] { first, first + 1, first + 2, first + 3 };
        }

        private void AddSupport(TrackSample sample, List<Vector3> vertices, List<int> triangles)
        {
            var ground = new Vector3(sample.Position.x, 0f, sample.Position.z);
            var top = sample.Position.y + railHeightMeters + railThicknessMeters + 0.35f;
            var postHeight = Mathf.Max(0.1f, top);
            var postCenter = ground + Vector3.up * (postHeight * 0.5f);
            var halfSpan = supportSpanMeters * 0.5f;
            AddBox(postCenter - sample.Right * halfSpan, sample.Right, sample.Tangent,
                supportWidthMeters, postHeight, supportDepthMeters, vertices, triangles);
            AddBox(postCenter + sample.Right * halfSpan, sample.Right, sample.Tangent,
                supportWidthMeters, postHeight, supportDepthMeters, vertices, triangles);
            AddBox(ground + Vector3.up * top, sample.Right, sample.Tangent,
                supportSpanMeters + supportWidthMeters, supportWidthMeters, supportDepthMeters,
                vertices, triangles);
        }

        private static void AddBox(Vector3 center, Vector3 right, Vector3 forward, float width, float height,
            float depth, List<Vector3> vertices, List<int> triangles)
        {
            var x = right.normalized * width * 0.5f;
            var y = Vector3.up * height * 0.5f;
            var z = forward.normalized * depth * 0.5f;
            var points = new[]
            {
                center - x - y - z, center + x - y - z, center - x + y - z, center + x + y - z,
                center - x - y + z, center + x - y + z, center - x + y + z, center + x + y + z
            };
            AddQuad(points[0], points[2], points[3], points[1], vertices, triangles);
            AddQuad(points[4], points[5], points[7], points[6], vertices, triangles);
            AddQuad(points[0], points[4], points[6], points[2], vertices, triangles);
            AddQuad(points[1], points[3], points[7], points[5], vertices, triangles);
            AddQuad(points[0], points[1], points[5], points[4], vertices, triangles);
            AddQuad(points[2], points[6], points[7], points[3], vertices, triangles);
        }

        private static void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            List<Vector3> vertices, List<int> triangles)
        {
            var first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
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

        private void CreateMaterials()
        {
            var shader = railMaterial != null ? railMaterial.shader : ConveyorShaders.Lit;
            if (shader == null)
                return;

            generatedRailMaterial = railMaterial != null
                ? new Material(railMaterial) { hideFlags = HideFlags.DontSave }
                : new Material(shader) { hideFlags = HideFlags.DontSave };
            generatedSupportMaterial = railMaterial != null
                ? new Material(railMaterial) { hideFlags = HideFlags.DontSave }
                : new Material(shader) { hideFlags = HideFlags.DontSave };
            generatedFloorMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            SetMaterialColor(generatedRailMaterial, railColor);
            SetMaterialColor(generatedSupportMaterial, supportColor);
            SetMaterialColor(generatedFloorMaterial, floorColor);
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
        }

        private void OnDrawGizmos()
        {
            if (configuration == null)
                return;

            var result = TrackGeometryBuilder.Build(configuration);
            if (result.Path.Segments.Count == 0)
                return;

            Gizmos.color = new Color(0.1f, 0.8f, 0.95f, 1f);
            var step = Mathf.Max(5f, result.Path.TotalLengthMeters / 100f);
            var previous = transform.TransformPoint(result.Path.SampleAtDistance(0f).Position + Vector3.up * railHeightMeters);
            for (var distance = step; distance <= result.Path.TotalLengthMeters; distance += step)
            {
                var current = transform.TransformPoint(result.Path.SampleAtDistance(distance).Position + Vector3.up * railHeightMeters);
                Gizmos.DrawLine(previous, current);
                previous = current;
            }
            if (result.Path.TotalLengthMeters > 0f)
            {
                var end = transform.TransformPoint(result.Path.SampleAtDistance(result.Path.TotalLengthMeters).Position + Vector3.up * railHeightMeters);
                Gizmos.DrawLine(previous, end);
            }
        }

        private void DestroyGeneratedAssets()
        {
            foreach (var piece in switchPieces)
            {
                DestroyGeneratedObject(piece.GameObject);
                DestroyGeneratedObject(piece.Mesh);
            }
            switchPieces.Clear();

            foreach (var platform in liftPlatforms)
            {
                DestroyGeneratedObject(platform.GameObject);
                DestroyGeneratedObject(platform.Mesh);
            }
            liftPlatforms.Clear();

            var filter = GetComponent<MeshFilter>();
            if (generatedMesh != null)
            {
                if (filter != null && filter.sharedMesh == generatedMesh)
                    filter.sharedMesh = null;
                DestroyGeneratedObject(generatedMesh);
                generatedMesh = null;
            }
            DestroyGeneratedObject(generatedRailMaterial);
            DestroyGeneratedObject(generatedSupportMaterial);
            DestroyGeneratedObject(generatedFloorMaterial);
            generatedRailMaterial = null;
            generatedSupportMaterial = null;
            generatedFloorMaterial = null;
        }

        private static void DestroyGeneratedObject(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Destroy(value);
            else
                DestroyImmediate(value);
        }
    }
}