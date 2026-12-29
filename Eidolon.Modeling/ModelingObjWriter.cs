using System.Globalization;
using System.Numerics;
using System.Text;

namespace Eidolon.Modeling
{
    internal static class ModelingObjWriter
    {
        public static void Write(string objPath, string materialPath, IReadOnlyList<ModelingMesh> model, CancellationToken token)
        {
            UTF8Encoding encoding = new(false);
            using StreamWriter materials = new(new FileStream(materialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), encoding);
            using StreamWriter geometry = new(new FileStream(objPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), encoding);
            materials.NewLine = "\n";
            geometry.NewLine = "\n";
            geometry.WriteLine("# Eidolon");
            geometry.WriteLine("mtllib " + Path.GetFileName(materialPath));
            int vertexCount = 0;
            int normalCount = 0;
            for (int partIndex = 0; partIndex < model.Count; partIndex++)
            {
                token.ThrowIfCancellationRequested();
                ModelingMesh part = model[partIndex];
                string partName = CleanName(part.Name);
                string materialName = (partIndex + 1).ToString(CultureInfo.InvariantCulture) + "_" + partName;
                materials.WriteLine("newmtl " + materialName);
                materials.WriteLine("Kd " + FormatVector(part.Color));
                materials.WriteLine("Ks 0 0 0");
                materials.WriteLine("d 1");
                materials.WriteLine("illum 1");
                geometry.WriteLine("o " + partName);
                bool[] used = new bool[part.Vertices.Length];
                foreach (int index in part.Faces)
                {
                    if (index >= 0)
                    {
                        used[index] = true;
                    }
                }
                // OBJ numbers vertices across the whole file. Skip triangle-only vertices such as unused cap centers.
                int[] vertexNumbers = new int[part.Vertices.Length];
                int[] normalNumbers = new int[part.Vertices.Length];
                for (int index = 0; index < part.Vertices.Length; index++)
                {
                    if (used[index] == false)
                    {
                        continue;
                    }
                    geometry.WriteLine("v " + FormatVector(part.Vertices[index]));
                    vertexNumbers[index] = ++vertexCount;
                    if (part.Normals.Length > 0)
                    {
                        geometry.WriteLine("vn " + FormatVector(part.Normals[index]));
                        normalNumbers[index] = ++normalCount;
                    }
                }
                geometry.WriteLine("usemtl " + materialName);
                if (part.Normals.Length > 0)
                {
                    geometry.WriteLine("s 1");
                }
                else
                {
                    geometry.WriteLine("s off");
                }
                for (int face = 0; face < part.Faces.Length; face += 4)
                {
                    StringBuilder line = new("f");
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int index = part.Faces[face + corner];
                        if (index < 0)
                        {
                            continue;
                        }
                        line.Append(' ').Append(vertexNumbers[index].ToString(CultureInfo.InvariantCulture));
                        if (normalNumbers[index] > 0)
                        {
                            line.Append("//").Append(normalNumbers[index].ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    geometry.WriteLine(line.ToString());
                }
            }
        }

        private static string CleanName(string name)
        {
            StringBuilder cleaned = new(name.Length);
            foreach (char character in name)
            {
                if (char.IsWhiteSpace(character) == true)
                {
                    cleaned.Append('_');
                    continue;
                }
                if (char.IsControl(character) == true)
                {
                    cleaned.Append('_');
                    continue;
                }
                cleaned.Append(character);
            }
            return cleaned.ToString();
        }

        private static string FormatVector(Vector3 vector)
        {
            return FormatNumber(vector.X) + " " + FormatNumber(vector.Y) + " " + FormatNumber(vector.Z);
        }

        private static string FormatNumber(float value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }
    }
}
