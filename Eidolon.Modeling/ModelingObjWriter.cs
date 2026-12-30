using System.Globalization;
using System.Numerics;
using System.Text;

namespace Eidolon.Modeling
{
    internal static class ModelingObjWriter
    {
        public static void Write(string objPath, string materialPath, string texturePath, ModelingAssembly assembly, CancellationToken token)
        {
            IReadOnlyList<ModelingMesh> model = assembly.Meshes;
            if (assembly.Texture != null)
            {
                using FileStream image = new(texturePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                ModelingPng.Write(image, assembly.Texture.Size, 3, assembly.Texture.Pixels);
            }
            UTF8Encoding encoding = new(false);
            using StreamWriter materials = new(new FileStream(materialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), encoding);
            using StreamWriter geometry = new(new FileStream(objPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), encoding);
            materials.NewLine = "\n";
            geometry.NewLine = "\n";
            geometry.WriteLine("# Eidolon");
            geometry.WriteLine("mtllib " + Path.GetFileName(materialPath));
            int vertexCount = 0;
            int normalCount = 0;
            int coordinateCount = 0;
            for (int partIndex = 0; partIndex < model.Count; partIndex++)
            {
                token.ThrowIfCancellationRequested();
                ModelingMesh part = model[partIndex];
                string partName = CleanName(part.Name);
                string materialName = (partIndex + 1).ToString(CultureInfo.InvariantCulture) + "_" + partName;
                WriteMaterial(materials, materialName, part, Path.GetFileName(texturePath));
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
                int firstCoordinate = coordinateCount + 1;
                foreach (Vector2 coordinate in part.TextureCoordinates)
                {
                    // OBJ measures texture height from the bottom edge.
                    geometry.WriteLine("vt " + FormatNumber(coordinate.X) + " " + FormatNumber(1 - coordinate.Y));
                    coordinateCount++;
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
                        if (part.TextureCoordinates.Length > 0)
                        {
                            line.Append('/').Append((firstCoordinate + part.TextureFaces[face + corner]).ToString(CultureInfo.InvariantCulture));
                            if (normalNumbers[index] > 0)
                            {
                                line.Append('/').Append(normalNumbers[index].ToString(CultureInfo.InvariantCulture));
                            }
                            continue;
                        }
                        if (normalNumbers[index] > 0)
                        {
                            line.Append("//").Append(normalNumbers[index].ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    geometry.WriteLine(line.ToString());
                }
            }
        }

        private static void WriteMaterial(StreamWriter materials, string name, ModelingMesh part, string textureName)
        {
            materials.WriteLine("newmtl " + name);
            if (part.TextureCoordinates.Length > 0)
            {
                materials.WriteLine("Kd 1 1 1");
                materials.WriteLine(ModelingMaterialFile.TextureCommand + textureName);
            }
            else
            {
                materials.WriteLine("Kd " + FormatVector(part.Color));
            }
            if (part.Gloss > ModelingMesh.DefaultGloss)
            {
                materials.WriteLine("Ks " + FormatVector(new Vector3(part.Gloss / 2)));
                materials.WriteLine("Ns " + FormatNumber(1000 * part.Gloss * part.Gloss));
                materials.WriteLine("illum 2");
            }
            else
            {
                materials.WriteLine("Ks 0 0 0");
                materials.WriteLine("illum 1");
            }
            materials.WriteLine("d 1");
            materials.WriteLine("Pr " + FormatNumber(1 - part.Gloss));
            if (part.IsMetal == true)
            {
                materials.WriteLine("Pm 1");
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
