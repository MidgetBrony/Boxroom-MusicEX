using System.IO;
using System.IO.Compression;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    // The mesh is exported in the Unity prototype's sleeve coordinates. Embedded platform-neutral
    // assets let the running game create the model using its own Unity version and shaders.
    internal static class VinylAssets
    {
        internal static Mesh Mesh { get; private set; }
        internal static Material Vinyl { get; private set; }
        internal static Material Cover { get; private set; }
        internal static Material Paper { get; private set; }
        internal static Material Back { get; private set; }

        private static Texture2D color;
        private static Texture2D normal;
        private static Texture2D smoothness;

        internal static void Load()
        {
            if (Mesh != null)
                return;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null || !lit.isSupported)
                throw new InvalidOperationException("BOXROOM's URP Lit shader is unavailable.");

            try
            {
                color = LoadTexture("Vinyl-COL.png", linear: false);
                normal = LoadTexture("Vinyl-NRML.png", linear: true);
                smoothness = LoadTexture("Vinyl-Smoothness.png", linear: true);

                Vinyl = MakeMaterial(lit, "MusicEX vinyl", Color.white);
                Vinyl.SetTexture("_BaseMap", color);
                Vinyl.SetTexture("_BumpMap", normal);
                Vinyl.SetFloat("_BumpScale", .48f);
                Vinyl.EnableKeyword("_NORMALMAP");
                Vinyl.SetTexture("_MetallicGlossMap", smoothness);
                Vinyl.SetFloat("_Smoothness", .82f);
                Vinyl.EnableKeyword("_METALLICSPECGLOSSMAP");

                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                Shader artwork = unlit != null && unlit.isSupported ? unlit : lit;
                Cover = MakeMaterial(artwork, "MusicEX cover artwork", Color.white);
                Paper = MakeMaterial(lit, "MusicEX sleeve edge", new Color32(198, 180, 146, 255));
                Back = MakeMaterial(artwork, "MusicEX track-list backing", new Color32(35, 45, 54, 255));
                Mesh = LoadMesh();
            }
            catch
            {
                Release();
                throw;
            }
        }

        internal static void Release()
        {
            Object.Destroy(Mesh);
            Object.Destroy(Vinyl);
            Object.Destroy(Cover);
            Object.Destroy(Paper);
            Object.Destroy(Back);
            Object.Destroy(color);
            Object.Destroy(normal);
            Object.Destroy(smoothness);
            Mesh = null;
        }

        private static Material MakeMaterial(Shader shader, string name, Color color)
        {
            var material = new Material(shader) { name = name, color = color };
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", .08f);
            return material;
        }

        private static Mesh LoadMesh()
        {
            using Stream stream = Open("Vinyl.mesh.gz");
            using var reader = new BinaryReader(new GZipStream(stream, CompressionMode.Decompress));
            int vertexCount = reader.ReadInt32();
            int indexCount = reader.ReadInt32();
            var points = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var tangents = new Vector4[vertexCount];
            var uv = new Vector2[vertexCount];
            var indices = new int[indexCount];

            for (int i = 0; i < vertexCount; i++)
            {
                points[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                tangents[i] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }
            for (int i = 0; i < indexCount; i++)
                indices[i] = reader.ReadInt32();

            // The imported mesh has separate vertices for each paper label. Keep the
            // original spindle hole and give the labels their own material and artwork UVs.
            const float labelRadius = .05f;
            var discIndices = new List<int>(indexCount);
            var labelIndices = new List<int>();
            bool IsLabelVertex(int i) =>
                points[i].x * points[i].x + points[i].y * points[i].y < labelRadius * labelRadius
                && Mathf.Abs(normals[i].z) > .5f;

            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                List<int> target = IsLabelVertex(a) && IsLabelVertex(b) && IsLabelVertex(c)
                    ? labelIndices : discIndices;
                target.Add(a);
                target.Add(b);
                target.Add(c);
            }

            foreach (int i in labelIndices)
            {
                float x = normals[i].z < 0 ? points[i].x : -points[i].x;
                uv[i] = new Vector2(.5f + x / (2 * labelRadius), .5f + points[i].y / (2 * labelRadius));
            }

            var mesh = new Mesh
            {
                name = "MusicEX vinyl",
                vertices = points,
                normals = normals,
                tangents = tangents,
                uv = uv,
                subMeshCount = 2
            };
            mesh.SetTriangles(discIndices, 0);
            mesh.SetTriangles(labelIndices, 1);
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Texture2D LoadTexture(string name, bool linear)
        {
            using Stream stream = Open(name);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true, linear: linear) { name = name };
            if (texture.LoadImage(bytes.ToArray(), markNonReadable: true))
                return texture;

            Object.Destroy(texture);
            throw new InvalidDataException($"MusicEX could not decode {name}.");
        }

        private static Stream Open(string name) =>
            typeof(VinylAssets).Assembly.GetManifestResourceStream("Boxroom_MusicEX.RecordAssets." + name)
            ?? throw new FileNotFoundException("MusicEX vinyl resource is missing.", name);
    }
}
