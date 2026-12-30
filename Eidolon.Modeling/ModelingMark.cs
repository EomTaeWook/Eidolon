using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    // One flat color area. Its points lie in the plane of a side, in the local coordinates of the painted part.
    internal class ModelingMark
    {
        private const int MaximumMarks = 256;
        private const int MaximumPoints = 128;
        private const int CurveSteps = 6;
        private const int EllipseSteps = 48;
        private readonly Vector2[] _points;
        private readonly float[] _radii;

        private ModelingMark(string label, IReadOnlyList<ModelingSide> sides, Vector2 depth, Vector3 color, Vector2[] points, float[] radii)
        {
            Label = label;
            Sides = sides;
            Depth = depth;
            Color = color;
            _points = points;
            _radii = radii;
            Minimum = new Vector2(float.PositiveInfinity);
            Maximum = new Vector2(float.NegativeInfinity);
            for (int index = 0; index < points.Length; index++)
            {
                float radius = 0;
                if (radii.Length > 0)
                {
                    radius = radii[index];
                }
                Minimum = Vector2.Min(Minimum, points[index] - new Vector2(radius));
                Maximum = Vector2.Max(Maximum, points[index] + new Vector2(radius));
            }
        }

        public string Label
        {
            get;
        }

        public IReadOnlyList<ModelingSide> Sides
        {
            get;
        }

        // The lowest and highest coordinate on the view axis. Both are zero when the mark only colors the visible surface.
        public Vector2 Depth
        {
            get;
        }

        public bool HasDepth
        {
            get
            {
                return Depth.Y > Depth.X;
            }
        }

        public Vector3 Color
        {
            get;
        }

        public Vector2 Minimum
        {
            get;
        }

        public Vector2 Maximum
        {
            get;
        }

        public static List<ModelingMark> ReadAll(JsonArray values)
        {
            if (values.Count > MaximumMarks)
            {
                throw new InvalidDataException("A part supports at most 256 marks.");
            }
            List<ModelingMark> marks = new(values.Count);
            for (int index = 0; index < values.Count; index++)
            {
                string label = "mark " + (index + 1).ToString(CultureInfo.InvariantCulture);
                try
                {
                    marks.Add(Read(label, values[index].AsObject()));
                }
                catch (Exception error) when (error is InvalidOperationException or InvalidDataException or FormatException or NullReferenceException)
                {
                    throw new InvalidDataException("Invalid " + label + ": " + error.Message, error);
                }
            }
            return marks;
        }

        // Reflect the marks together with their part across the X=0 plane.
        public static void Reflect(JsonArray marks)
        {
            foreach (JsonNode mark in marks)
            {
                switch (mark["view"].GetValue<string>())
                {
                    case "left":
                        mark["view"] = "right";
                        ReflectDepth(mark);
                        continue;
                    case "right":
                        mark["view"] = "left";
                        ReflectDepth(mark);
                        continue;
                    case "sides":
                        ReflectDepth(mark);
                        continue;
                }
                if (mark["points"] is JsonArray points)
                {
                    foreach (JsonNode point in points)
                    {
                        point[0] = -point[0].GetValue<float>();
                    }
                }
                if (mark["center"] is JsonArray center)
                {
                    center[0] = -center[0].GetValue<float>();
                }
                if (mark["rotation"] != null)
                {
                    mark["rotation"] = -mark["rotation"].GetValue<float>();
                }
            }
        }

        private static void ReflectDepth(JsonNode mark)
        {
            if (mark["depth"] is JsonArray depth)
            {
                float lowest = depth[0].GetValue<float>();
                depth[0] = -depth[1].GetValue<float>();
                depth[1] = -lowest;
            }
        }

        // Negative inside the mark and positive outside.
        public float FindDistance(Vector2 point)
        {
            if (_radii.Length > 0)
            {
                return FindLineDistance(point);
            }
            float closest = float.PositiveInfinity;
            bool isInside = false;
            Vector2 previous = _points[^1];
            foreach (Vector2 current in _points)
            {
                Vector2 edge = previous - current;
                Vector2 offset = point - current;
                float amount = Math.Clamp(Vector2.Dot(offset, edge) / edge.LengthSquared(), 0, 1);
                closest = MathF.Min(closest, Vector2.DistanceSquared(offset, edge * amount));
                bool startsAbove = current.Y > point.Y;
                bool endsAbove = previous.Y > point.Y;
                if (startsAbove != endsAbove)
                {
                    if (offset.X < edge.X * offset.Y / edge.Y)
                    {
                        isInside = isInside == false;
                    }
                }
                previous = current;
            }
            float distance = MathF.Sqrt(closest);
            if (isInside == true)
            {
                return -distance;
            }
            return distance;
        }

        private float FindLineDistance(Vector2 point)
        {
            float closest = float.PositiveInfinity;
            for (int index = 1; index < _points.Length; index++)
            {
                Vector2 edge = _points[index] - _points[index - 1];
                Vector2 offset = point - _points[index - 1];
                float amount = Math.Clamp(Vector2.Dot(offset, edge) / edge.LengthSquared(), 0, 1);
                float radius = float.Lerp(_radii[index - 1], _radii[index], amount);
                closest = MathF.Min(closest, Vector2.Distance(offset, edge * amount) - radius);
            }
            return closest;
        }

        private static ModelingMark Read(string label, JsonObject value)
        {
            Vector3 color = ModelingGeometry.ReadColor(value["color"]);
            string view = value["view"].GetValue<string>();
            string kind = value["kind"].GetValue<string>();
            label += " (" + kind + ", " + view + ")";
            IReadOnlyList<ModelingSide> sides = ReadSides(view);
            Vector2 depth = Vector2.Zero;
            if (value["depth"] != null)
            {
                Vector3 range = ModelingGeometry.ReadValues(value["depth"], 2);
                depth = new Vector2(range.X, range.Y);
                if (depth.X >= depth.Y)
                {
                    throw new InvalidDataException("The depth of a mark needs its lower value first.");
                }
                // Such a mark is the same from both ends of the axis. Use the side whose depth equals the local coordinate.
                sides = new[] { FindPositiveSide(sides[0]) };
            }
            switch (kind)
            {
                case "ellipse":
                    return new ModelingMark(label, sides, depth, color, ReadEllipse(value), Array.Empty<float>());
                case "fill":
                    List<Vector3> outline = ReadPoints(value, 2, true);
                    if (outline.Count < 3)
                    {
                        throw new InvalidDataException("A filled mark needs at least three distinct points.");
                    }
                    return new ModelingMark(label, sides, depth, color, outline.Select(point => new Vector2(point.X, point.Y)).ToArray(), Array.Empty<float>());
                case "line":
                    List<Vector3> path = ReadPoints(value, 3, false);
                    if (path.Count < 2)
                    {
                        throw new InvalidDataException("A line mark needs at least two distinct points.");
                    }
                    return new ModelingMark(label, sides, depth, color, path.Select(point => new Vector2(point.X, point.Y)).ToArray(), path.Select(point => MathF.Max(point.Z, 0) / 2).ToArray());
                default:
                    throw new InvalidDataException("Unknown mark kind: " + kind);
            }
        }

        private static IReadOnlyList<ModelingSide> ReadSides(string view)
        {
            switch (view)
            {
                case "front":
                    return new[] { ModelingSide.Front };
                case "back":
                    return new[] { ModelingSide.Back };
                case "left":
                    return new[] { ModelingSide.Left };
                case "right":
                    return new[] { ModelingSide.Right };
                case "sides":
                    return new[] { ModelingSide.Left, ModelingSide.Right };
                case "top":
                    return new[] { ModelingSide.Top };
                case "bottom":
                    return new[] { ModelingSide.Bottom };
                default:
                    throw new InvalidDataException("Unknown mark view: " + view);
            }
        }

        private static ModelingSide FindPositiveSide(ModelingSide side)
        {
            switch (side)
            {
                case ModelingSide.Back:
                    return ModelingSide.Front;
                case ModelingSide.Right:
                    return ModelingSide.Left;
                case ModelingSide.Bottom:
                    return ModelingSide.Top;
                default:
                    return side;
            }
        }

        private static Vector2[] ReadEllipse(JsonObject value)
        {
            Vector3 center = ModelingGeometry.ReadValues(value["center"], 2);
            Vector3 size = ModelingGeometry.ReadValues(value["size"], 2);
            if (MathF.Min(size.X, size.Y) <= 0)
            {
                throw new InvalidDataException("An ellipse mark needs a positive size.");
            }
            (float sine, float cosine) = MathF.SinCos(value["rotation"].GetValue<float>() * MathF.PI / 180);
            Vector2[] points = new Vector2[EllipseSteps];
            for (int index = 0; index < points.Length; index++)
            {
                (float vertical, float horizontal) = MathF.SinCos(MathF.Tau * index / points.Length);
                horizontal *= size.X / 2;
                vertical *= size.Y / 2;
                points[index] = new Vector2(center.X + horizontal * cosine - vertical * sine, center.Y + horizontal * sine + vertical * cosine);
            }
            return points;
        }

        private static List<Vector3> ReadPoints(JsonObject value, int length, bool isClosed)
        {
            JsonArray values = value["points"].AsArray();
            if (values.Count > MaximumPoints)
            {
                throw new InvalidDataException("A mark supports at most 128 points.");
            }
            List<Vector3> points = new(values.Count);
            foreach (JsonNode item in values)
            {
                AddDistinct(points, ModelingGeometry.ReadValues(item, length));
            }
            if (isClosed == true)
            {
                RemoveRepeatedEnd(points);
            }
            if (value["smooth"]?.GetValue<bool>() != true)
            {
                return points;
            }
            if (points.Count < 3)
            {
                return points;
            }
            List<Vector3> curve = new(points.Count * CurveSteps + 1);
            int segments = points.Count - 1;
            if (isClosed == true)
            {
                segments = points.Count;
            }
            for (int segment = 0; segment < segments; segment++)
            {
                Vector3 start = points[segment];
                Vector3 end = points[(segment + 1) % points.Count];
                Vector3 before = start;
                Vector3 after = end;
                if (isClosed == true)
                {
                    before = points[(segment + points.Count - 1) % points.Count];
                    after = points[(segment + 2) % points.Count];
                }
                else
                {
                    before = points[Math.Max(segment - 1, 0)];
                    after = points[Math.Min(segment + 2, points.Count - 1)];
                }
                for (int step = 0; step < CurveSteps; step++)
                {
                    AddDistinct(curve, FindCurvePoint(before, start, end, after, step / (float)CurveSteps));
                }
            }
            if (isClosed == true)
            {
                RemoveRepeatedEnd(curve);
                return curve;
            }
            AddDistinct(curve, points[^1]);
            return curve;
        }

        private static Vector3 FindCurvePoint(Vector3 before, Vector3 start, Vector3 end, Vector3 after, float amount)
        {
            Vector3 slope = (end - before) * amount;
            Vector3 bend = (before * 2 - start * 5 + end * 4 - after) * (amount * amount);
            Vector3 twist = (start * 3 - before - end * 3 + after) * (amount * amount * amount);
            return start + (slope + bend + twist) / 2;
        }

        private static void AddDistinct(List<Vector3> points, Vector3 point)
        {
            if (points.Count > 0)
            {
                if (IsSamePlace(points[^1], point) == true)
                {
                    return;
                }
            }
            points.Add(point);
        }

        private static void RemoveRepeatedEnd(List<Vector3> points)
        {
            while (points.Count > 1)
            {
                if (IsSamePlace(points[0], points[^1]) == false)
                {
                    return;
                }
                points.RemoveAt(points.Count - 1);
            }
        }

        private static bool IsSamePlace(Vector3 first, Vector3 second)
        {
            return Vector2.DistanceSquared(new Vector2(first.X, first.Y), new Vector2(second.X, second.Y)) < 1e-12f;
        }
    }
}
