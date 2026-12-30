using System.Numerics;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    internal static class ModelingBudget
    {
        // Mirrored copies of explicit faces differ only by the rounding of their sums.
        private const float SameError = 0.01f;

        public static void Reduce(IReadOnlyDictionary<string, JsonObject> parts, IReadOnlyDictionary<string, long> triangleCounts, int limit, List<string> notes, CancellationToken token)
        {
            // Start every part at its coarsest shape. Spend the remaining triangles where the surface is farthest from the requested one.
            // Parts with the same steps advance together. Otherwise one of two mirrored parts could stay coarser.
            List<List<ModelingDetailStep>> steps = new();
            List<List<string>> groups = new();
            foreach ((string name, JsonObject part) in parts)
            {
                token.ThrowIfCancellationRequested();
                List<ModelingDetailStep> partSteps = FindSteps(part, triangleCounts[name], limit);
                int group = steps.FindIndex(known => HaveSameDetail(known, partSteps));
                if (group < 0)
                {
                    group = groups.Count;
                    steps.Add(partSteps);
                    groups.Add(new List<string>());
                }
                groups[group].Add(name);
            }
            long total = 0;
            for (int group = 0; group < groups.Count; group++)
            {
                total += steps[group][0].TriangleCount * groups[group].Count;
            }
            if (total > limit)
            {
                IEnumerable<string> largest = Enumerable.Range(0, groups.Count).OrderByDescending(group => steps[group][0].TriangleCount).SelectMany(group => groups[group].Select(name => name + " " + steps[group][0].TriangleCount)).Take(8);
                throw new InvalidDataException("The parts cannot fit the requested triangle limit. They need at least " + total + " of " + limit + " triangles. Reduce explicit mesh faces and skin points or use fewer parts. Largest parts: " + string.Join(", ", largest) + ".");
            }
            int[] selected = new int[groups.Count];
            bool[] finished = new bool[groups.Count];
            while (true)
            {
                int coarsest = -1;
                for (int group = 0; group < groups.Count; group++)
                {
                    if (finished[group] == true)
                    {
                        continue;
                    }
                    if (selected[group] == steps[group].Count - 1)
                    {
                        finished[group] = true;
                        continue;
                    }
                    if (coarsest < 0)
                    {
                        coarsest = group;
                        continue;
                    }
                    if (steps[group][selected[group]].Error > steps[coarsest][selected[coarsest]].Error)
                    {
                        coarsest = group;
                    }
                }
                if (coarsest < 0)
                {
                    break;
                }
                int current = selected[coarsest];
                long added = steps[coarsest][current + 1].TriangleCount - steps[coarsest][current].TriangleCount;
                long nextTotal = total + added * groups[coarsest].Count;
                if (nextTotal > limit)
                {
                    finished[coarsest] = true;
                    continue;
                }
                total = nextTotal;
                selected[coarsest]++;
            }
            for (int group = 0; group < groups.Count; group++)
            {
                foreach (string name in groups[group])
                {
                    RecordStep(parts[name], name, steps[group][selected[group]], notes);
                }
            }
        }

        private static bool HaveSameDetail(List<ModelingDetailStep> first, List<ModelingDetailStep> second)
        {
            if (first.Count != second.Count)
            {
                return false;
            }
            for (int step = 0; step < first.Count; step++)
            {
                if (first[step].TriangleCount != second[step].TriangleCount)
                {
                    return false;
                }
                if (first[step].Segments != second[step].Segments)
                {
                    return false;
                }
                if (first[step].Level != second[step].Level)
                {
                    return false;
                }
                if (MathF.Abs(first[step].Error - second[step].Error) > MathF.Max(first[step].Error, second[step].Error) * SameError)
                {
                    return false;
                }
            }
            return true;
        }

        private static List<ModelingDetailStep> FindSteps(JsonObject part, long triangleCount, int limit)
        {
            List<ModelingDetailStep> steps = new();
            int level = ModelingGeometry.ReadSubdivision(part);
            string shape = part["shape"].GetValue<string>();
            if (shape is "loft" or "ellipsoid")
            {
                int segments = ModelingGeometry.ReadSegments(part);
                float radius = ModelingGeometry.FindLargestRadius(part);
                int minimum = 3;
                while (minimum < segments)
                {
                    steps.Add(new ModelingDetailStep(minimum, 0, ModelingGeometry.CountRoundTriangles(part, minimum), radius * (1 - MathF.Cos(MathF.PI / minimum))));
                    minimum++;
                    if (minimum == 4)
                    {
                        continue;
                    }
                    if (segments % 2 == 0)
                    {
                        // An even ring keeps four-corner caps.
                        minimum++;
                    }
                }
                if (level == 0)
                {
                    steps.Add(new ModelingDetailStep(segments, 0, ModelingGeometry.CountRoundTriangles(part, segments), 0));
                    return steps;
                }
            }
            if (level == 0)
            {
                steps.Add(new ModelingDetailStep(0, 0, triangleCount, 0));
                return steps;
            }
            (Vector3[] vertices, int[] indices, int[] faces) = ModelingGeometry.CreateShape(ModelingGeometry.FindOriginalSide(part));
            while (level > 0)
            {
                // A level that exceeds the limit on its own can never be chosen. Refining it only to measure it would waste memory.
                if (ModelingSubdivision.CountTriangles(vertices, faces, level) <= limit)
                {
                    break;
                }
                level--;
            }
            float[] errors = ModelingSubdivision.MeasureErrors(vertices, faces, level);
            for (int step = 0; step <= level; step++)
            {
                long stepCount = indices.Length / 3;
                if (step > 0)
                {
                    stepCount = ModelingSubdivision.CountTriangles(vertices, faces, step);
                }
                float error = 0;
                if (step < level)
                {
                    error = errors[step];
                }
                steps.Add(new ModelingDetailStep(0, step, stepCount, error));
            }
            return steps;
        }

        private static void RecordStep(JsonObject part, string name, ModelingDetailStep step, List<string> notes)
        {
            if (step.Segments > 0)
            {
                if (step.Segments != ModelingGeometry.ReadSegments(part))
                {
                    part["segments"] = step.Segments;
                }
            }
            int level = ModelingGeometry.ReadSubdivision(part);
            if (level == step.Level)
            {
                return;
            }
            part["subdivide"] = step.Level;
            notes.Add("The triangle ceiling lowered subdivide of " + name + " from " + level + " to " + step.Level + ".");
            if (part["smooth"] != null)
            {
                // Keep the rounded shading that the requested refinement would have had.
                part["smooth"] = true;
            }
        }
    }
}
