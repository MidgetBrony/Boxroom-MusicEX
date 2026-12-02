using System.IO;
using System.IO.Compression;
using HarmonyLib;
using SteamShelf.Materials;
using SteamShelf.Placeables;
using SteamShelf.PlayerTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    internal static class RecordPlayerAssets
    {
        private static Part deck;
        private static Part tonearm;
        private static Part disc;
        private static Material deckMaterial;
        private static Mesh texturedDeck;
        private static readonly Dictionary<Color32, Material> finishes = new();
        private static readonly Color32 BlackFinish = new Color32(25, 27, 31, 255);
        private static readonly AccessTools.FieldRef<PlaceablePainter, PlaceablePainter.PaintSection[]> paintSections =
            AccessTools.FieldRefAccess<PlaceablePainter, PlaceablePainter.PaintSection[]>("allPaintSections");
        private static readonly AccessTools.FieldRef<PlaceablePainter, MaterialData.MaterialSurfaceType> paintTypes =
            AccessTools.FieldRefAccess<PlaceablePainter, MaterialData.MaterialSurfaceType>("acceptsSurfaceTypeMaterial");
        private static readonly AccessTools.FieldRef<PlaceablePainter, PlaceablePainter.PaintSection[]> basePaintSections =
            AccessTools.FieldRefAccess<PlaceablePainter, PlaceablePainter.PaintSection[]>("allPaintSectionRenderers");
        private static Material discMaterial;
        private static Material labelMaterial;
        private static readonly List<Texture2D> textures = new();
        private static Pose[] tonearmFrames;
        private static Pose[] discFrames;
        private static int frameRate;

        internal static GameObject Create(PlaceableData data)
        {
            Load();
            var root = new GameObject(data.DisplayName) { layer = LayerMask.NameToLayer("Prop"), tag = "Prop" };
            root.SetActive(false);
            root.AddComponent<PlacementTag>().PlaceableData = data;
            Material finish = data.ID == RecordStorageFurniture.BlackPlayerId ? Finish(BlackFinish) : deckMaterial;
            var body = AddPart(root.transform, "Turntable", deck, finish).GetComponent<MeshRenderer>();
            body.sharedMaterials = new[] { finish, deckMaterial };
            var arm = AddPart(root.transform, "Tonearm", tonearm, deckMaterial);
            var record = AddPart(root.transform, "Record", disc, discMaterial);
            record.GetComponent<MeshRenderer>().sharedMaterials = new[] { discMaterial, labelMaterial };
            var collider = root.AddComponent<BoxCollider>();
            Bounds footprint = DeckBounds(body);
            collider.center = footprint.center;
            collider.size = footprint.size;
            var player = root.AddComponent<MusicExRecordPlayer>();
            player.Initialize(body, arm, record);
            ConfigurePainter(root, new[] { body },
                MaterialData.MaterialSurfaceType.FurniturePaint | MaterialData.MaterialSurfaceType.FurnitureWood);
            root.SetActive(true);
            return root;
        }

        internal static void ConfigurePainter(GameObject root, IEnumerable<MeshRenderer> panels,
            MaterialData.MaterialSurfaceType surfaceTypes)
        {
            var painter = root.AddComponent<PlaceablePainter>();
            paintTypes(painter) = surfaceTypes;
            paintSections(painter) = panels.Select(renderer => new PlaceablePainter.PaintSection
            {
                Renderer = renderer,
                MaterialIndexes = new[] { 0 }
            }).ToArray();
        }

        private static Bounds DeckBounds(Renderer body) =>
            new(body.transform.localRotation * body.localBounds.center + body.transform.localPosition, body.localBounds.size);

        private static Material Finish(Color32 color)
        {
            color.a = 255;
            if (!finishes.TryGetValue(color, out Material material))
            {
                material = new Material(deckMaterial) { name = "MusicEX painted turntable", color = color };
                material.SetFloat("_Smoothness", .42f);
                finishes.Add(color, material);
            }
            return material;
        }

        [HarmonyPatch(typeof(ObjectPlacer), "CalculatePreviewLocalBounds")]
        private static class PlacementFootprint
        {
            private static bool Prefix(GameObject ___preview, ref Bounds __result)
            {
                if (___preview == null)
                    return true;

                // Native bounds include inactive renderers, including animated media and doors.
                if (___preview.TryGetComponent<MusicExRecordPlayer>(out var recordPlayer))
                    __result = DeckBounds(recordPlayer.Body);
                else if (___preview.TryGetComponent<MusicExCassettePlayer>(out _))
                    __result = CassetteAssets.PlayerBounds;
                else
                    return true;
                return false;
            }
        }

        [HarmonyPatch(typeof(PlaceablePainter), nameof(PlaceablePainter.SetNewPaintedMaterial), typeof(Material))]
        private static class ApplyFinish
        {
            private static bool Prefix(PlaceablePainter __instance, Material newMaterial)
            {
                if (!__instance.TryGetComponent<MusicExRecordPlayer>(out var player))
                    return true;
                if (newMaterial == null)
                    return false;

                Texture texture = newMaterial.mainTexture;
                bool textured = texture != null && texture.width > 2 && texture.height > 2;
                var filter = player.Body.GetComponent<MeshFilter>();
                filter.sharedMesh = textured ? texturedDeck : deck.Mesh;
                ApplyHousingMaterial(__instance, player.Body, textured ? newMaterial : Finish(newMaterial.color));
                return false;
            }
        }

        private static void ApplyHousingMaterial(PlaceablePainter painter, MeshRenderer renderer, Material finish)
        {
            Material[] materials = renderer.sharedMaterials;
            materials[0] = finish;
            renderer.sharedMaterials = materials;
            // Refresh the housing caches without instancing or changing the hardware materials.
            paintSections(painter)[0].CachedMaterials = materials;
            foreach (var section in basePaintSections(painter))
                if (section.Renderer == renderer)
                    section.CachedMaterials = materials;
        }

        [HarmonyPatch(typeof(ObjectPlacer), nameof(ObjectPlacer.CommitPlacement))]
        private static class PreserveFinishOnMove
        {
            private static void Postfix(GameObject ___sourcePrefab, GameObject __result)
            {
                if (__result == null || ___sourcePrefab == null
                    || !__result.TryGetComponent<PlaceablePainter>(out var painter)
                    || !___sourcePrefab.TryGetComponent<PlaceablePainter>(out var previous))
                    return;

                string paintId = previous.CurrentMaterialID;
                if (string.IsNullOrEmpty(paintId))
                    return;
                if (__result.TryGetComponent<MusicExRecordPlayer>(out var placed)
                    && ___sourcePrefab.TryGetComponent<MusicExRecordPlayer>(out var source))
                {
                    placed.Body.GetComponent<MeshFilter>().sharedMesh = source.Body.GetComponent<MeshFilter>().sharedMesh;
                    ApplyHousingMaterial(painter, placed.Body, source.Body.sharedMaterial);
                }
                else if (__result.GetComponent<PlacementTag>()?.PlaceableData?.ID is not
                    (RecordStorageFurniture.BoxId or RecordStorageFurniture.ShelfId
                    or RecordStorageFurniture.CassetteBoxId or RecordStorageFurniture.CassetteShelfId))
                    return;

                painter.SetSavedMaterialID(paintId);
            }
        }

        internal static Pose SampleTonearm(float time) => Sample(tonearmFrames, time);
        internal static Pose SampleDisc(float time) => Sample(discFrames, time);

        private static Pose Sample(Pose[] frames, float seconds)
        {
            float frame = Mathf.Clamp(seconds * frameRate, 0f, frames.Length - 1);
            int start = Mathf.FloorToInt(frame);
            Pose from = frames[start];
            Pose to = frames[Mathf.Min(start + 1, frames.Length - 1)];
            return new Pose(Vector3.Lerp(from.position, to.position, frame - start),
                Quaternion.Slerp(from.rotation, to.rotation, frame - start));
        }

        private static Transform AddPart(Transform root, string name, Part part, Material material)
        {
            var child = new GameObject(name) { layer = root.gameObject.layer };
            child.transform.SetParent(root, false);
            child.transform.SetLocalPositionAndRotation(part.Pose.position, part.Pose.rotation);
            child.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
            return child.transform;
        }

        private static void Load()
        {
            if (deck.Mesh != null)
                return;

            try
            {
                using Stream source = Open("Turntable.model.gz");
                using var reader = new BinaryReader(new GZipStream(source, CompressionMode.Decompress));
                if (reader.ReadInt32() != 2)
                    throw new InvalidDataException("Unsupported MusicEX turntable model.");
                int housingIndexCount = reader.ReadInt32();
                deck = ReadPart(reader, "Turntable deck", housingIndexCount: housingIndexCount);
                tonearm = ReadPart(reader, "Turntable tonearm");
                disc = ReadPart(reader, "Turntable record", separateLabel: true);
                frameRate = reader.ReadInt32();
                var count = reader.ReadInt32();
                tonearmFrames = new Pose[count];
                discFrames = new Pose[count];
                for (int i = 0; i < count; i++)
                {
                    tonearmFrames[i] = ReadPose(reader);
                    discFrames[i] = ReadPose(reader);
                }

                deckMaterial = MakeMaterial("Turntable", "Player_Player_AlbedoTransparency.png",
                    "Player_Player_Normal.png", "Player_Player_MetallicSmoothness.png");
                discMaterial = MakeMaterial("Record", "Vinyl_texture.png",
                    "diski_Vinyl_Normal.png", "diski_Vinyl_MetallicSmoothness.png");
                labelMaterial = new Material(discMaterial.shader) { name = "MusicEX turntable record label" };
                labelMaterial.SetTexture("_BaseMap", LoadTexture("TurntableLabel.png", linear: false));
                labelMaterial.SetFloat("_Smoothness", .15f);
            }
            catch
            {
                Release();
                throw;
            }
        }

        private static Part ReadPart(BinaryReader reader, string name, bool separateLabel = false, int housingIndexCount = 0)
        {
            Pose pose = ReadPose(reader);
            int vertices = reader.ReadInt32();
            int indexCount = reader.ReadInt32();
            var points = new Vector3[vertices];
            var normals = new Vector3[vertices];
            var tangents = new Vector4[vertices];
            var uv = new Vector2[vertices];
            var indices = new int[indexCount];
            for (int i = 0; i < vertices; i++)
            {
                points[i] = ReadVector(reader);
                normals[i] = ReadVector(reader);
                tangents[i] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }
            for (int i = 0; i < indices.Length; i++)
                indices[i] = reader.ReadInt32();

            var mesh = new Mesh { name = name, vertices = points, normals = normals, tangents = tangents };
            if (separateLabel)
            {
                // The supplied disc has separate paper-label vertices on each face.
                var vinylIndices = new List<int>(indexCount);
                var labelIndices = new List<int>();
                bool IsLabel(int vertex) => Mathf.Abs(normals[vertex].y) > .8f
                    && new Vector2(points[vertex].x, points[vertex].z).sqrMagnitude < .049f * .049f;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    List<int> faces = IsLabel(a) && IsLabel(b) && IsLabel(c) ? labelIndices : vinylIndices;
                    faces.Add(a);
                    faces.Add(b);
                    faces.Add(c);
                }
                foreach (int vertex in labelIndices.Distinct())
                    uv[vertex] *= 2f; // The label fills the bottom-left quarter of the source atlas.
                mesh.subMeshCount = 2;
                mesh.SetTriangles(vinylIndices, 0);
                mesh.SetTriangles(labelIndices, 1);
            }
            else if (housingIndexCount > 0)
            {
                mesh.subMeshCount = 2;
                mesh.SetTriangles(indices, 0, housingIndexCount, 0);
                mesh.SetTriangles(indices, housingIndexCount, indices.Length - housingIndexCount, 1);
                texturedDeck = BuildTexturedDeck(points, normals, tangents, uv, indices, housingIndexCount);
            }
            else
                mesh.triangles = indices;
            mesh.uv = uv;
            mesh.UploadMeshData(true);
            return new Part(pose, mesh);
        }

        private static Mesh BuildTexturedDeck(Vector3[] points, Vector3[] normals, Vector4[] tangents,
            Vector2[] uv, int[] indices, int housingIndexCount)
        {
            var mappedPoints = new List<Vector3>(points);
            var mappedNormals = new List<Vector3>(normals);
            var mappedUv = new List<Vector2>(uv);
            var mappedIndices = new int[housingIndexCount];
            const float metersPerTile = .37f;
            for (int i = 0; i < housingIndexCount; i += 3)
            {
                Vector3 normal = Vector3.Cross(points[indices[i + 1]] - points[indices[i]],
                    points[indices[i + 2]] - points[indices[i]]);
                float x = Mathf.Abs(normal.x), y = Mathf.Abs(normal.y), z = Mathf.Abs(normal.z);
                for (int j = i; j < i + 3; j++)
                {
                    int index = indices[j];
                    Vector3 point = points[index];
                    mappedIndices[j] = mappedPoints.Count;
                    mappedPoints.Add(point);
                    mappedNormals.Add(normals[index]);
                    // Project each face as a unit, so bevels never interpolate between UV axes.
                    Vector2 projection = y >= x && y >= z ? new Vector2(point.x, point.z)
                        : x >= z ? new Vector2(point.z, point.y) : new Vector2(point.x, point.y);
                    mappedUv.Add(projection / metersPerTile + Vector2.one * .5f);
                }
            }

            var mesh = new Mesh { name = "MusicEX turntable with furniture UVs", subMeshCount = 2 };
            mesh.SetVertices(mappedPoints);
            mesh.SetNormals(mappedNormals);
            mesh.SetUVs(0, mappedUv);
            mesh.SetTriangles(mappedIndices, 0);
            mesh.SetTriangles(indices, housingIndexCount, indices.Length - housingIndexCount, 1);
            mesh.RecalculateTangents();
            Vector4[] mappedTangents = mesh.tangents;
            // Hardware still samples the original model's maps and tangents.
            Array.Copy(tangents, mappedTangents, tangents.Length);
            mesh.tangents = mappedTangents;
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Vector3 ReadVector(BinaryReader reader) =>
            new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        private static Pose ReadPose(BinaryReader reader) => new(ReadVector(reader),
            new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));

        private static Material MakeMaterial(string name, string color, string normal, string metal)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var material = new Material(lit) { name = "MusicEX " + name };
            material.SetTexture("_BaseMap", LoadTexture(color, linear: false));
            material.SetTexture("_BumpMap", LoadTexture(normal, linear: true));
            material.SetFloat("_BumpScale", .55f);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", LoadTexture(metal, linear: true));
            material.SetFloat("_Smoothness", .75f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            return material;
        }

        private static Texture2D LoadTexture(string file, bool linear)
        {
            using Stream stream = Open(file);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true, linear: linear) { name = file };
            textures.Add(texture);
            if (!texture.LoadImage(bytes.ToArray(), markNonReadable: true))
                throw new InvalidDataException("Could not load MusicEX turntable texture " + file);
            return texture;
        }

        private static Stream Open(string name) =>
            typeof(RecordPlayerAssets).Assembly.GetManifestResourceStream("Boxroom_MusicEX.TurntableAssets." + name)
            ?? throw new FileNotFoundException("MusicEX turntable resource is missing.", name);

        internal static void Release()
        {
            Object.Destroy(deck.Mesh);
            Object.Destroy(texturedDeck);
            texturedDeck = null;
            Object.Destroy(tonearm.Mesh);
            Object.Destroy(disc.Mesh);
            foreach (Material finish in finishes.Values)
                Object.Destroy(finish);
            finishes.Clear();
            Object.Destroy(deckMaterial);
            Object.Destroy(discMaterial);
            Object.Destroy(labelMaterial);
            foreach (Texture2D texture in textures)
                Object.Destroy(texture);
            textures.Clear();
            deck = tonearm = disc = default;
            tonearmFrames = discFrames = null;
        }

        private readonly struct Part
        {
            internal readonly Pose Pose;
            internal readonly Mesh Mesh;

            internal Part(Pose pose, Mesh mesh)
            {
                Pose = pose;
                Mesh = mesh;
            }
        }
    }
}
