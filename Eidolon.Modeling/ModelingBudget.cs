using System.Numerics;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    internal static class ModelingBudget
    {
        public static void Reduce(IReadOnlyList<JsonObject> parts, IReadOnlyList<ModelingMesh> meshes, int limit, List<string> notes, CancellationToken token)
        {
            // Start every part at its coarsest shape. Spend the remaining triangles where the surface is farthest from the requested one.
            List<List<ModelingDetailStep>> steps = new(parts.Count);
            int[] selected = new int[parts.Count];
            bool[] finished = new bool[parts.Count];
            long total = 0;
            for (int index = 0; index < parts.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                List<ModelingDetailStep> partSteps = FindSteps(parts[index], meshes[index]);
                steps.Add(partSteps);
                total += partSteps[0].TriangleCount;
            }
            if (total > limit)
            {
                IEnumerable<string> largest = Enumerable.Range(0, parts.Count).OrderByDescending(index => steps[index][0].TriangleCount).Take(8).Select(index => meshes[index].Name + " " + steps[index][0].TriangleCount);
                throw new InvalidDataException("The parts cannot fit the requested triangle limit. They need at least " + total + " of " + limit + " triangles. Reduce explicit mesh faces and skin points or use fewer parts. Largest parts: " + string.Join(", ", largest) + ".");
            }
            while (true)
            {
                int coarsest = -1;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (finished[index] == true)
                    {
                        continue;
                    }
                    if (selected[index] == steps[index].Count - 1)
                    {
                        finished[index] = true;
                        continue;
                    }
                    if (coarsest < 0)
                    {
                        coarsest = index;
                        continue;
                    }
                    if (steps[index][selected[index]].Error > steps[coarsest][selected[coarsest]].Error)
                    {
                        coarsest = index;
                    }
                }
                if (coarsest < 0)
                {
                    break;
                }
                int current = selected[coarsest];
                long nextTotal = total - steps[coarsest][current].TriangleCount + steps[coarsest][current + 1].TriangleCount;
                if (nextTotal > limit)
                {
                    finished[coarsest] = true;
                    continue;
                }
                total = nextTotal;
                selected[coarsest]++;
            }
            for (int index = 0; index < parts.Count; index++)
            {
                RecordStep(parts[index], meshes[index].Name, steps[index][selected[index]], notes);
            }
        }

        private static List<ModelingDetailStep> FindSteps(JsonObject part, ModelingMesh mesh)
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
                steps.Add(new ModelingDetailStep(0, 0, mesh.Indices.Length / 3, 0));
                return steps;
            }
            (Vector3[] vertices, int[] indices, int[] faces) = ModelingGeometry.CreateShape(part);
            float[] errors = ModelingSubdivision.MeasureErrors(vertices, faces, level);
            steps.Add(new ModelingDetailStep(0, 0, indices.Length / 3, errors[0]));
            long triangleCount = faces.Count(corner => corner >= 0) * 2L;
            for (int step = 1; step <= level; step++)
            {
                float error = 0;
                if (step < level)
                {
                    error = errors[step];
                }
                steps.Add(new ModelingDetailStep(0, step, triangleCount, error));
                triangleCount *= 4;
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
