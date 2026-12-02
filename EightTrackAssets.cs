using System.IO;
using System.IO.Compression;
using MelonLoader;
using SteamShelf.Media;
using SteamShelf.Media.Albums;
using SteamShelf.Placeables;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    internal static class EightTrackUnlock
    {
        private static MelonPreferences_Entry<bool> unlocked;
        private static int pending;

        internal static bool IsUnlocked => unlocked?.Value == true;

        internal static bool HasMarker(string folder) =>
            File.Exists(Path.Combine(folder, "8track.txt")) || File.Exists(Path.Combine(folder, "8.txt"));

        internal static void Register(MelonPreferences_Category preferences)
        {
            unlocked = preferences.CreateEntry("EightTrackUnlocked", false, is_hidden: true, dont_save_default: true);
            AlbumLibrarySystem.OnLibraryReady += OnLibraryReady;
            OnLibraryReady(AlbumLibrarySystem.GetKnownAlbums());
        }

        internal static void Release()
        {
            AlbumLibrarySystem.OnLibraryReady -= OnLibraryReady;
            unlocked = null;
            System.Threading.Interlocked.Exchange(ref pending, 0);
        }

        private static void OnLibraryReady(IReadOnlyList<AlbumData> albums)
        {
            if (!IsUnlocked && albums.Any(album => !string.IsNullOrEmpty(album.FolderPath) && HasMarker(album.FolderPath)))
                Discover();
        }

        internal static void Discover()
        {
            if (!IsUnlocked)
                System.Threading.Interlocked.Exchange(ref pending, 1);
        }

        internal static void Check()
        {
            if (System.Threading.Interlocked.Exchange(ref pending, 0) == 0 || IsUnlocked || unlocked == null)
                return;

            unlocked.Value = true;
            MelonPreferences.Save();
            RecordStorageFurniture.RefreshCatalogue();
        }
    }

    internal static class EightTrackAssets
    {
        internal const float Width = .1024f;
        internal const float Length = .1398f;
        internal const float Thickness = .0209f;
        private static readonly Bounds DeckBounds = new(new Vector3(0f, .0848f, 0f), new Vector3(.5377f, .1696f, .3676f));
        private static readonly List<Object> resources = new();
        private static Mesh[] deck;
        private static Mesh cartridge;
        private static Material[] deckMaterials;
        private static Material cartridgeMaterial;
        private static Sprite icon;

        internal static MeshRenderer AddCartridge(Transform parent)
        {
            Load();
            return Part(parent, "Cartridge shell", cartridge, cartridgeMaterial);
        }

        internal static MeshRenderer AddCover(Transform parent)
        {
            var label = GameObject.CreatePrimitive(PrimitiveType.Quad);
            label.name = "Cartridge label";
            label.layer = parent.gameObject.layer;
            label.transform.SetParent(parent, false);
            label.transform.localPosition = new Vector3(0f, -.013f, -.0107f);
            label.transform.localScale = new Vector3(.082f, .101f, 1f);
            Collider collider = label.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            var renderer = label.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = VinylAssets.Cover;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        internal static GameObject CreatePlayer(PlaceableData data)
        {
            Load();
            VinylAssets.Load();
            var root = new GameObject(data.DisplayName) { layer = LayerMask.NameToLayer("Prop"), tag = "Prop" };
            root.SetActive(false);
            root.AddComponent<PlacementTag>().PlaceableData = data;
            for (int i = 0; i < deck.Length; i++)
                Part(root.transform, "Deck", deck[i], deckMaterials[i]);

            var loaded = new GameObject("Loaded cartridge") { layer = root.layer };
            loaded.transform.SetParent(root.transform, false);
            // The contact end enters first, with the print on top.
            loaded.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
            AddCartridge(loaded.transform);
            MeshRenderer label = AddCover(loaded.transform);
            var collider = root.AddComponent<BoxCollider>();
            collider.center = DeckBounds.center;
            collider.size = DeckBounds.size;
            root.AddComponent<MusicExEightTrackPlayer>().Initialize(loaded.transform, label);
            root.SetActive(true);
            return root;
        }

        internal static Sprite GetIcon()
        {
            if (icon != null)
                return icon;
            Texture2D texture = ReadTexture("Player.png");
            icon = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
            resources.Add(icon);
            return icon;
        }

        private static MeshRenderer Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var part = new GameObject(name) { layer = parent.gameObject.layer };
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private static void Load()
        {
            if (deck != null)
                return;
            try
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                using var deckReader = new BinaryReader(new GZipStream(Open("Deck.mesh.gz"), CompressionMode.Decompress));
                int parts = deckReader.ReadInt32();
                if (parts != 8)
                    throw new InvalidDataException("Unexpected 8-track deck mesh layout.");
                deck = new Mesh[parts];
                for (int i = 0; i < parts; i++)
                    deck[i] = ReadMesh(deckReader, "8-track deck part");
                using var tapeReader = new BinaryReader(new GZipStream(Open("Cartridge.mesh.gz"), CompressionMode.Decompress));
                cartridge = ReadMesh(tapeReader, "8-track cartridge");
                deckMaterials = new[]
                {
                    NewMaterial(shader, new Color32(39, 37, 35, 255), .3f),
                    NewMaterial(shader, new Color32(171, 171, 165, 255), .45f, .55f),
                    NewMaterial(shader, new Color32(162, 29, 28, 255), .45f),
                    NewMaterial(shader, new Color32(159, 113, 77, 255), .25f, map: ReadTexture("Wood.jpg")),
                    NewMaterial(shader, new Color32(235, 224, 200, 255), .3f),
                    NewMaterial(shader, new Color32(83, 81, 78, 255), .65f, .6f),
                    NewMaterial(shader, new Color32(61, 59, 58, 255), .6f, .6f),
                    NewMaterial(shader, new Color32(208, 182, 119, 255), .38f),
                };
                cartridgeMaterial = NewMaterial(shader, Color.white, .31f, map: ReadTexture("Cartridge.jpg"));
            }
            catch
            {
                Release();
                throw;
            }
        }

        private static Material NewMaterial(Shader shader, Color color, float smoothness,
            float metal = 0f, Texture2D map = null)
        {
            var material = new Material(shader) { color = color };
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metal);
            if (map != null)
                material.SetTexture("_BaseMap", map);
            resources.Add(material);
            return material;
        }

        private static Mesh ReadMesh(BinaryReader reader, string name)
        {
            int count = reader.ReadInt32();
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            var indices = new int[count];
            for (int i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                indices[i] = i;
            }
            var mesh = new Mesh { name = name, indexFormat = count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = indices;
            mesh.UploadMeshData(true);
            resources.Add(mesh);
            return mesh;
        }

        private static Texture2D ReadTexture(string name)
        {
            using Stream source = Open(name);
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = name };
            resources.Add(texture);
            if (!texture.LoadImage(bytes.ToArray(), true))
                throw new InvalidDataException("Could not load " + name);
            return texture;
        }

        private static Stream Open(string name) =>
            typeof(EightTrackAssets).Assembly.GetManifestResourceStream("Boxroom_MusicEX.EightTrackAssets." + name)
            ?? throw new FileNotFoundException("Missing 8-track asset", name);

        internal static void Release()
        {
            foreach (Object resource in resources)
                Object.Destroy(resource);
            resources.Clear();
            deck = null;
            cartridge = null;
            deckMaterials = null;
            cartridgeMaterial = null;
            icon = null;
        }
    }

    internal sealed class MusicExEightTrackPlayer : MusicExAlbumPlayer
    {
        [SerializeField] private Transform cartridge;
        [SerializeField] private MeshRenderer cover;
        private float load;

        internal override AlbumPhysicalFormat Format => AlbumPhysicalFormat.EightTrack;

        internal void Initialize(Transform loaded, MeshRenderer label)
        {
            cartridge = loaded;
            cover = label;
            ApplyLoad();
        }

        internal override void OnAlbum(AlbumData album)
        {
            var artwork = MediaTextureCache.GetCoverArt(album);
            var map = new MaterialPropertyBlock();
            map.SetTexture("_BaseMap", artwork != null ? artwork : Texture2D.whiteTexture);
            map.SetColor("_BaseColor", artwork != null ? Color.white : new Color32(67, 72, 77, 255));
            cover.SetPropertyBlock(map);
        }

        private void LateUpdate()
        {
            float target = IsPlaying ? 1f : 0f;
            if (load == target)
                return;
            load = Mathf.MoveTowards(load, target, Time.unscaledDeltaTime / .62f);
            ApplyLoad();
        }

        private void ApplyLoad()
        {
            // The opening is centered at (x .144, y .118), just over the transport buttons.
            cartridge.localPosition = new Vector3(.1438f, .1183f, Mathf.SmoothStep(.250f, .132f, load));
            cartridge.gameObject.SetActive(load > 0f);
        }
    }
}
