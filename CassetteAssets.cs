using System.IO;
using System.IO.Compression;
using MelonLoader.Utils;
using SteamShelf.Media;
using SteamShelf.Media.Albums;
using SteamShelf.Placeables;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using TMPro;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    internal static class CassetteAssets
    {
        internal const float CaseWidth = .110f;
        internal const float CaseHeight = .071f;
        internal const float CaseDepth = .019f;
        internal static readonly Bounds PlayerBounds = new(new Vector3(0, .075f, .006f), new Vector3(.34f, .15f, .123f));
        private static readonly List<Object> resources = new();
        private static readonly Dictionary<Vector2Int, Mesh> printMeshes = new();
        private static Mesh radio, door, doorGlass, button, tape, reelA, reelB;
        private static Material housing, doorFrame, window, tapeMaterial, mountedTapeMaterial, mountedReelMaterial;
        private static Material clearShell, clearRim, paper, trackListShade;
        private static TMP_FontAsset labelFont;

        internal static Material CaseShell { get { Load(); return clearShell; } }
        internal static Material CaseRim { get { Load(); return clearRim; } }
        internal static Material InsertPaper { get { Load(); return paper; } }
        internal static Material TrackListShade { get { Load(); return trackListShade; } }
        private static Pose[] doorFrames;
        private static Pose tapeMount, buttonRest;
        private static Vector3 buttonPressed, reelAPosition, reelBPosition;

        internal static GameObject CreatePlayer(PlaceableData data)
        {
            Load();
            var root = new GameObject(data.DisplayName) { layer = LayerMask.NameToLayer("Prop"), tag = "Prop" };
            root.SetActive(false);
            root.AddComponent<PlacementTag>().PlaceableData = data;
            Part(root.transform, "Cassette-corder housing", radio, housing);
            Transform doorRoot = Part(root.transform, "Cassette door", door, doorFrame);
            var glazing = Part(doorRoot, "Cassette door window", doorGlass, window).GetComponent<MeshRenderer>();
            glazing.shadowCastingMode = ShadowCastingMode.Off;
            Transform play = Part(root.transform, "Play button", button, housing);
            Transform loadedTape = CreateTape(doorRoot, "Loaded cassette", mounted: true);
            var collider = root.AddComponent<BoxCollider>();
            // Collision follows the body. The handle and door animation sit outside the placement volume.
            collider.center = PlayerBounds.center;
            collider.size = PlayerBounds.size;

            var player = root.AddComponent<MusicExCassettePlayer>();
            player.Initialize(doorRoot, play, loadedTape);
            root.SetActive(true);
            return root;
        }

        internal static Transform CreateTape(Transform parent, string name, bool mounted = false)
        {
            Load();
            Material material = mounted ? mountedTapeMaterial : tapeMaterial;
            Transform root = Part(parent, name, tape, material);
            Material reelMaterial = mounted ? mountedReelMaterial : material;
            // Bring the teeth just behind the front of the tape shell so they read through the deck window.
            Vector3 reelOffset = mounted ? Vector3.forward * .0018f : Vector3.zero;
            Part(root, "Left reel", reelA, reelMaterial).localPosition = reelAPosition + reelOffset;
            Part(root, "Right reel", reelB, reelMaterial).localPosition = reelBPosition + reelOffset;
            AddTitle(root, "Tape title A", new Vector3(-.0007f, -.0175f, .00408f), Quaternion.Euler(0, 180, 180));
            AddTitle(root, "Tape title B", new Vector3(.0009f, -.0191f, -.00414f), Quaternion.Euler(0, 0, 180));
            return root;
        }

        internal static void SetTapeTitle(Transform root, string title)
        {
            if (root == null)
                return;

            string text = string.IsNullOrWhiteSpace(title) ? string.Empty : title.Trim()
                .Replace('\r', ' ').Replace('\n', ' ');
            root.Find("Tape title A").GetComponent<TextMeshPro>().text = text;
            root.Find("Tape title B").GetComponent<TextMeshPro>().text = text;
        }

        private static void AddTitle(Transform root, string name, Vector3 position, Quaternion rotation)
        {
            var child = new GameObject(name) { layer = root.gameObject.layer };
            child.transform.SetParent(root, false);
            child.transform.SetLocalPositionAndRotation(position, rotation);
            child.transform.localScale = Vector3.one * .01f;
            TextMeshPro text = child.AddComponent<TextMeshPro>();
            text.font = GetLabelFont();
            text.rectTransform.sizeDelta = new Vector2(5.65f, 1.16f);
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color32(35, 54, 93, 255);
            text.fontSize = 10f;
            text.enableAutoSizing = true;
            text.fontSizeMin = 2.4f;
            text.fontSizeMax = 10f;
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.renderer.shadowCastingMode = ShadowCastingMode.Off;
            text.renderer.receiveShadows = false;
        }

        private static TMP_FontAsset GetLabelFont()
        {
            if (labelFont != null)
                return labelFont;
            try
            {
                string cache = Path.Combine(MelonEnvironment.UserDataDirectory, "Boxroom-MusicEX");
                Directory.CreateDirectory(cache);
                string path = Path.Combine(cache, "I-Eat-Crayons.ttf");
                using Stream source = Open("I-Eat-Crayons.ttf");
                using var bytes = new MemoryStream();
                source.CopyTo(bytes);
                byte[] fontBytes = bytes.ToArray();
                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(fontBytes))
                    File.WriteAllBytes(path, fontBytes);
                labelFont = TMP_FontAsset.CreateFontAsset(path, 0, 64, 7, GlyphRenderMode.SDFAA, 512, 512);
                if (labelFont != null)
                {
                    labelFont.name = "I Eat Crayons";
                    // Draw the writing after the translucent tape, before the clear case panels.
                    labelFont.material.renderQueue = (int)RenderQueue.Transparent + 4;
                    labelFont.material.SetFloat("_CullMode", (float)CullMode.Back);
                    if (TMP_Settings.defaultFontAsset != null)
                        labelFont.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
                    return labelFont;
                }
            }
            catch (Exception error)
            {
                MelonLoader.MelonLogger.Warning($"MusicEX used the game font for cassette labels: {error.Message}");
            }
            return TMP_Settings.defaultFontAsset;
        }

        private static Transform Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var child = new GameObject(name) { layer = parent.gameObject.layer };
            child.transform.SetParent(parent, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
            return child.transform;
        }

        internal static void ApplyMechanism(Transform doorTransform, Transform play, Transform loadedTape, float progress)
        {
            const float doorOpen = .22f;
            const float tapeAligned = .32f;
            const float tapeSeated = .70f;
            const float doorClosed = .92f;

            float opening = Mathf.Min(Mathf.InverseLerp(0f, doorOpen, progress),
                Mathf.InverseLerp(doorClosed, tapeSeated, progress));
            float frame = opening * (doorFrames.Length - 1);
            int start = Mathf.FloorToInt(frame);
            Pose a = doorFrames[start];
            Pose b = doorFrames[Mathf.Min(start + 1, doorFrames.Length - 1)];
            doorTransform.SetLocalPositionAndRotation(Vector3.Lerp(a.position, b.position, frame - start),
                Quaternion.Slerp(a.rotation, b.rotation, frame - start));
            play.SetLocalPositionAndRotation(Vector3.Lerp(buttonRest.position, buttonPressed,
                Mathf.InverseLerp(doorClosed, 1f, progress)), buttonRest.rotation);

            // At the guide entrance the tape's bottom edge clears the top of the door.
            // Leave room for the thicker tape edge to pass the rear retention tab.
            // The last few millimetres settle back into the seated depth.
            const float guideHeight = .088f;
            float approach = Mathf.InverseLerp(doorOpen, tapeAligned, progress);
            float insertion = Mathf.InverseLerp(tapeAligned, tapeSeated, progress);
            float height = Mathf.Lerp(guideHeight, 0f, insertion) + .012f * (1f - approach);
            float clearance = .002f * Mathf.SmoothStep(0f, 1f, height / .008f);
            float depth = Mathf.SmoothStep(.019f, 0f, approach) + clearance;
            loadedTape.SetLocalPositionAndRotation(tapeMount.position + new Vector3(0f, height, depth), tapeMount.rotation);
            bool visible = progress >= doorOpen;
            if (loadedTape.gameObject.activeSelf != visible)
                loadedTape.gameObject.SetActive(visible);
        }

        private static void Load()
        {
            if (radio != null)
                return;
            try
            {
                using var reader = new BinaryReader(new GZipStream(Open("Cassette.model.gz"), CompressionMode.Decompress));
                if (reader.ReadInt32() != 2)
                    throw new InvalidDataException("Unsupported MusicEX cassette model.");
                radio = ReadMesh(reader, "Cassette-corder housing");
                door = ReadMesh(reader, "Cassette door");
                doorGlass = ReadMesh(reader, "Cassette door glass");
                button = ReadMesh(reader, "Play button");
                tapeMount = ReadPose(reader);
                tape = ReadMesh(reader, "Tape");
                reelAPosition = ReadVector(reader);
                reelA = ReadMesh(reader, "Tape reel A");
                reelBPosition = ReadVector(reader);
                reelB = ReadMesh(reader, "Tape reel B");
                tapeMount = OrientTapeInDeck(tapeMount, (reelAPosition + reelBPosition) * .5f);
                doorFrames = new Pose[reader.ReadInt32()];
                for (int i = 0; i < doorFrames.Length; i++)
                    doorFrames[i] = ReadPose(reader);
                buttonRest = ReadPose(reader);
                buttonPressed = ReadVector(reader);

                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null || !lit.isSupported)
                    throw new InvalidOperationException("BOXROOM's URP Lit shader is unavailable.");
                Texture2D radioColor = ReadTexture("songyUsedBlack_Albedo.png", linear: false);
                Texture2D radioNormal = ReadTexture("songyUsedBlack_Normal.png", linear: true);
                housing = MakeMaterial(lit, "Songy cassette-corder", radioColor, false);
                doorFrame = MakeCutoutMaterial(lit, "Songy cassette door frame", radioColor);
                window = MakeMaterial(lit, "Songy cassette window", radioColor, true);
                window.color = new Color(1f, 1f, 1f, .45f);
                window.SetShaderPassEnabled("ShadowCaster", false);
                window.renderQueue = (int)RenderQueue.Transparent + 6;
                foreach (Material material in new[] { housing, doorFrame, window })
                {
                    material.SetTexture("_BumpMap", radioNormal);
                    material.SetFloat("_BumpScale", .7f);
                    material.EnableKeyword("_NORMALMAP");
                }
                Texture2D tapeColor = ReadTexture("Cassette-Blank-Label.png", linear: false);
                tapeMaterial = MakeMaterial(lit, "MusicEX cassette tape", tapeColor, true);
                mountedTapeMaterial = MakeCutoutMaterial(lit, "MusicEX cassette loaded in deck", tapeColor);
                mountedReelMaterial = MakeCutoutMaterial(lit, "MusicEX cassette reel teeth", tapeColor);
                mountedReelMaterial.SetTexture("_EmissionMap", tapeColor);
                mountedReelMaterial.SetColor("_EmissionColor", new Color(.19f, .19f, .19f));
                mountedReelMaterial.EnableKeyword("_EMISSION");
                clearShell = MakeMaterial(lit, "Clear cassette shell", Texture2D.whiteTexture, true);
                clearShell.color = new Color(.79f, .88f, .96f, .10f);
                clearShell.SetFloat("_Smoothness", .72f);
                clearShell.SetFloat("_SpecularHighlights", 0f);
                clearShell.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                clearShell.SetFloat("_Cull", (float)CullMode.Off);
                clearShell.renderQueue += 8;
                clearRim = MakeMaterial(lit, "Clear cassette edge", Texture2D.whiteTexture, true);
                clearRim.color = new Color(.74f, .85f, .93f, .30f);
                clearRim.SetFloat("_Smoothness", .86f);
                clearRim.renderQueue += 9;
                paper = MakeMaterial(lit, "Cassette J-card paper", Texture2D.whiteTexture, false);
                paper.color = new Color32(232, 223, 200, 255);
                paper.SetFloat("_Smoothness", .05f);
                trackListShade = CreateTrackListShade(lit);
            }
            catch
            {
                Release();
                throw;
            }
        }

        private static Pose OrientTapeInDeck(Pose original, Vector3 reelMidpoint)
        {
            Quaternion rotation = original.rotation * Quaternion.AngleAxis(180f, Vector3.forward);
            // Keep the reel centers lined up with the deck spindles after turning the tape over.
            Vector3 correction = original.rotation * reelMidpoint - rotation * reelMidpoint;
            return new Pose(original.position + Vector3.up * correction.y, rotation);
        }

        private static Material MakeCutoutMaterial(Shader shader, string name, Texture2D map)
        {
            Material material = MakeMaterial(shader, name, map, false);
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", .5f);
            material.SetFloat("_ZWrite", 1f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)RenderQueue.AlphaTest;
            return material;
        }

        private static Material CreateTrackListShade(Shader lit)
        {
            var gradient = new Texture2D(1, 32, TextureFormat.RGBA32, false)
            {
                name = "MusicEX cassette track-list shading",
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[gradient.height];
            for (int y = 0; y < pixels.Length; y++)
            {
                byte alpha = (byte)Mathf.RoundToInt(Mathf.Lerp(163f, 211f, y / (float)(pixels.Length - 1)));
                pixels[y] = new Color32(10, 14, 20, alpha);
            }
            gradient.SetPixels32(pixels);
            gradient.Apply(false, true);
            resources.Add(gradient);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Material shade = MakeMaterial(unlit != null && unlit.isSupported ? unlit : lit,
                "MusicEX cassette track-list shade", gradient, true);
            // Print is opaque and the label text is transparent. Draw the shade between them.
            shade.renderQueue = (int)RenderQueue.Transparent - 5;
            return shade;
        }

        private static Material MakeMaterial(Shader shader, string name, Texture2D map, bool transparent)
        {
            var material = new Material(shader) { name = name };
            resources.Add(material);
            material.SetTexture("_BaseMap", map);
            material.SetFloat("_Smoothness", .33f);
            if (transparent)
            {
                material.SetOverrideTag("RenderType", "Transparent");
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            return material;
        }

        private static Mesh ReadMesh(BinaryReader reader, string name)
        {
            int count = reader.ReadInt32();
            int indexCount = reader.ReadInt32();
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var tangents = new Vector4[count];
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                positions[i] = ReadVector(reader);
                normals[i] = ReadVector(reader);
                tangents[i] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }

            var indices = new int[indexCount];
            for (int i = 0; i < indexCount; i++)
                indices[i] = reader.ReadInt32();
            var mesh = new Mesh { name = name, vertices = positions, normals = normals, tangents = tangents, uv = uv };
            resources.Add(mesh);
            mesh.triangles = indices;
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Pose ReadPose(BinaryReader reader) => new(ReadVector(reader),
            new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));

        private static Vector3 ReadVector(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        private static Texture2D ReadTexture(string name, bool linear)
        {
            using Stream source = Open(name);
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true, linear: linear) { name = name };
            resources.Add(texture);
            if (!texture.LoadImage(bytes.ToArray(), markNonReadable: true))
                throw new InvalidDataException("Could not load MusicEX cassette texture " + name);
            return texture;
        }

        internal static Stream Open(string name) =>
            typeof(CassetteAssets).Assembly.GetManifestResourceStream("Boxroom_MusicEX.CassetteAssets." + name)
            ?? throw new FileNotFoundException("MusicEX cassette resource is missing.", name);

        internal static Mesh GetInsertPrintMesh(float artworkAspect, float panelAspect)
        {
            const int steps = 512;
            var key = new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(steps * artworkAspect / panelAspect), 1, steps),
                Mathf.Clamp(Mathf.RoundToInt(steps * panelAspect / artworkAspect), 1, steps));
            if (printMeshes.TryGetValue(key, out Mesh print))
                return print;

            float halfWidth = key.x / (2f * steps);
            float halfHeight = key.y / (2f * steps);
            float[] x = { -.5f, -halfWidth, halfWidth, .5f };
            float[] y = { -.5f, -halfHeight, halfHeight, .5f };
            // The center displays the whole image. The outer strips sample its edge colors.
            float[] uvEdges = { .001f, .001f, .999f, .999f };
            var vertices = new Vector3[16];
            var uv = new Vector2[16];
            var indices = new List<int>(54);
            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    int corner = row * 4 + column;
                    vertices[corner] = new Vector3(x[column], y[row], 0f);
                    uv[corner] = new Vector2(uvEdges[column], uvEdges[row]);
                    if (row == 3 || column == 3)
                        continue;
                    indices.Add(corner);
                    indices.Add(corner + 4);
                    indices.Add(corner + 1);
                    indices.Add(corner + 1);
                    indices.Add(corner + 4);
                    indices.Add(corner + 5);
                }
            }
            print = new Mesh { name = "MusicEX proportioned cassette print", vertices = vertices, uv = uv };
            print.SetTriangles(indices, 0);
            print.RecalculateNormals();
            print.UploadMeshData(true);
            printMeshes.Add(key, print);
            resources.Add(print);
            return print;
        }

        internal static void Release()
        {
            if (labelFont != null)
            {
                foreach (Texture2D atlas in labelFont.atlasTextures)
                    Object.Destroy(atlas);
                Object.Destroy(labelFont.material);
                Object.Destroy(labelFont);
                labelFont = null;
            }
            foreach (Object resource in resources)
                Object.Destroy(resource);
            resources.Clear();
            printMeshes.Clear();
            radio = door = doorGlass = button = tape = reelA = reelB = null;
        }
    }

    internal sealed class MusicExCassettePlayer : MusicExAlbumPlayer
    {
        [SerializeField] private Transform door;
        [SerializeField] private Transform play;
        [SerializeField] private Transform tape;
        [SerializeField] private Transform leftReel;
        [SerializeField] private Transform rightReel;
        private float progress;

        internal override AlbumPhysicalFormat Format => AlbumPhysicalFormat.Cassette;

        internal void Initialize(Transform doorTransform, Transform button, Transform loadedTape)
        {
            door = doorTransform;
            play = button;
            tape = loadedTape;
            leftReel = tape.Find("Left reel");
            rightReel = tape.Find("Right reel");
            CassetteAssets.ApplyMechanism(door, play, tape, 0f);
        }

        internal override void OnAlbum(AlbumData album) => CassetteAssets.SetTapeTitle(tape, album.DisplayName);

        private void LateUpdate()
        {
            float target = IsPlaying ? 1f : 0f;
            if (progress != target)
            {
                progress = Mathf.MoveTowards(progress, target, Time.unscaledDeltaTime / 1.55f);
                CassetteAssets.ApplyMechanism(door, play, tape, progress);
            }
            if (progress == 1f)
            {
                float angle = Time.unscaledDeltaTime * 150f;
                leftReel.Rotate(Vector3.forward, angle, Space.Self);
                rightReel.Rotate(Vector3.forward, angle, Space.Self);
            }
        }
    }
}
