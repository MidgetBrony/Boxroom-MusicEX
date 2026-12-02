using System.IO;
using HarmonyLib;
using SteamShelf.Media;
using SteamShelf.Media.Albums;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    internal sealed class RecordSleeveView : MonoBehaviour
    {
        internal const float SleeveSize = .318f;
        private const float SlideDistance = .246f;
        private const float SlideDuration = .6f;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        // BOXROOM clones the held prop for both placement preview and commit. Unity
        // remaps serialized references to the clone's existing visual hierarchy.
        [SerializeField] private Renderer[] replacedRenderers;
        [SerializeField] private GameObject[] nativeWorldModels;
        [SerializeField] private bool[] originalWorldModelActive;
        [SerializeField] private bool[] originalEnabled;
        [SerializeField] private Transform sleeve;
        [SerializeField] private AlbumPhysicalFormat format;
        [SerializeField] private Texture displayedArtwork;
        private Transform slide;
        private Transform cassetteLid;
        private Transform cassetteTape;
        [SerializeField] private Transform cartridgePivot;
        private MeshRenderer vinyl;
        private TextMeshPro spineTitle;
        [SerializeField] private TextMeshPro cassetteSpineTitle;
        [SerializeField] private TextMeshPro cassetteSpineArtist;
        [SerializeField] private Renderer cover;
        [SerializeField] private Renderer insideCover;
        [SerializeField] private Renderer cassetteBackPrint;
        [SerializeField] private TextMeshPro tracks;
        [SerializeField] private Texture fallback;
        private MaterialPropertyBlock coverProperties;
        private float slideProgress;
        private bool open;
        private InspectUIAnchors inspectionAnchors;
        private Transform originalOpen;
        private Transform originalClose;
        private Transform originalPlay;
        private Transform recordOpen;
        private Transform cassetteClose;
        private Transform recordPlay;
        [SerializeField] private BoxCollider placedCollider;
        [SerializeField] private Vector3 placedCenter;
        [SerializeField] private Vector3 originalColliderCenter;
        [SerializeField] private Vector3 originalColliderSize;

        internal AlbumPhysicalFormat Format => format;
        private bool IsCassette => format == AlbumPhysicalFormat.Cassette;
        private bool IsEightTrack => format == AlbumPhysicalFormat.EightTrack;

        internal bool IsUsingSleeve => sleeve != null && sleeve.gameObject.activeSelf;

        internal static RecordSleeveView FindForFormat(Component owner, AlbumPhysicalFormat requested)
        {
            RecordSleeveView result = null;
            foreach (var view in owner.GetComponents<RecordSleeveView>())
            {
                if (view.Format == requested)
                    result = view;
                else
                    view.Clear();
            }
            return result;
        }

        internal static RecordSleeveView FindActive(Component owner)
        {
            if (!owner.TryGetComponent<RecordSleeveView>(out var first))
                return null;
            return first.IsUsingSleeve ? first : owner.GetComponents<RecordSleeveView>().FirstOrDefault(view => view.IsUsingSleeve);
        }

        internal void Build(Transform parent, Vector3 position, Quaternion rotation, float scale,
            Renderer[] nativeRenderers, TMP_Text nativeText, Texture fallbackTexture, bool includeRecord,
            AlbumPhysicalFormat albumFormat)
        {
            VinylAssets.Load();
            format = albumFormat;
            fallback = fallbackTexture;
            replacedRenderers = nativeRenderers;
            originalEnabled = new bool[nativeRenderers.Length];
            sleeve = Child(parent, format switch
            {
                AlbumPhysicalFormat.Cassette => "MusicEX Cassette Case",
                AlbumPhysicalFormat.EightTrack => "MusicEX 8-Track Cartridge",
                _ => "MusicEX Record Sleeve"
            });
            // Keep an incomplete model hidden until construction and metadata binding succeed.
            sleeve.gameObject.SetActive(false);
            sleeve.localPosition = position;
            sleeve.localRotation = rotation;
            sleeve.localScale = Vector3.one * scale;

            Renderer back;
            if (IsCassette)
                back = BuildCassetteCase(includeRecord);
            else if (IsEightTrack)
            {
                cartridgePivot = Child(sleeve, "Cartridge View");
                EightTrackAssets.AddCartridge(cartridgePivot);
                cover = EightTrackAssets.AddCover(cartridgePivot);
                back = Primitive("Cartridge track-list label", PrimitiveType.Quad, new Vector3(0, 0, .01065f),
                    new Vector3(.088f, .116f, 1f), VinylAssets.Back, cartridgePivot);
                back.transform.localRotation = Quaternion.Euler(0, 180, 0);
            }
            else
            {
                cover = Primitive("Cover", PrimitiveType.Quad, new Vector3(0, 0, -.004f),
                    new Vector3(SleeveSize, SleeveSize, 1), VinylAssets.Cover);
                back = Primitive("Back", PrimitiveType.Quad, new Vector3(0, 0, .004f),
                    new Vector3(SleeveSize, SleeveSize, 1), VinylAssets.Back);
                back.transform.localRotation = Quaternion.Euler(0, 180, 0);
                Primitive("Spine", PrimitiveType.Cube, new Vector3(-.158f, 0, 0),
                    new Vector3(.0018f, SleeveSize, .0074f), VinylAssets.Paper);
                Primitive("Top Seam", PrimitiveType.Cube, new Vector3(0, .158f, 0),
                    new Vector3(SleeveSize, .0018f, .0074f), VinylAssets.Paper);
                Primitive("Bottom Seam", PrimitiveType.Cube, new Vector3(0, -.158f, 0),
                    new Vector3(SleeveSize, .0018f, .0074f), VinylAssets.Paper);
            }

            Transform text = Child(IsEightTrack ? cartridgePivot : sleeve, "Track List");
            text.localPosition = new Vector3(0, 0, IsEightTrack ? .011f : IsCassette ? .0078f : .0045f);
            text.localRotation = back.transform.localRotation * (IsCassette ? Quaternion.Euler(0, 0, -90) : Quaternion.identity);
            text.localScale = Vector3.one * .01f;
            tracks = text.gameObject.AddComponent<TextMeshPro>();
            if (nativeText != null && nativeText.font != null)
                tracks.font = nativeText.font;
            tracks.rectTransform.sizeDelta = IsEightTrack ? new Vector2(7.6f, 10.4f) : IsCassette ? new Vector2(5.9f, 9.4f) : new Vector2(27, 27);
            tracks.alignment = TextAlignmentOptions.TopLeft;
            tracks.color = new Color32(244, 233, 210, 255);
            tracks.richText = false;
            tracks.fontSize = 18f;
            tracks.enableAutoSizing = true;
            tracks.fontSizeMin = IsCassette || IsEightTrack ? 2.1f : 7f;
            tracks.fontSizeMax = IsCassette || IsEightTrack ? 5.5f : 18f;
            tracks.overflowMode = TextOverflowModes.Truncate;
            ConfigureRenderer(tracks.renderer);

            if (IsCassette)
                BuildCassetteSpine();

            if (includeRecord && format == AlbumPhysicalFormat.Vinyl)
            {
                slide = Child(sleeve, "RecordSlide");
                slide.gameObject.AddComponent<MeshFilter>().sharedMesh = VinylAssets.Mesh;
                vinyl = slide.gameObject.AddComponent<MeshRenderer>();
                vinyl.sharedMaterials = new[] { VinylAssets.Vinyl, VinylAssets.Cover };
                ConfigureRenderer(vinyl);
            }
        }


        private Renderer BuildCassetteCase(bool inspected)
        {
            const float width = CassetteAssets.CaseWidth;
            const float height = CassetteAssets.CaseHeight;
            Material clear = CassetteAssets.CaseShell;
            Material rim = CassetteAssets.CaseRim;
            Material paper = CassetteAssets.InsertPaper;
            Renderer shellBack = Primitive("Clear back", PrimitiveType.Quad, new Vector3(0, 0, .0095f),
                new Vector3(width, height, 1), clear);
            shellBack.transform.localRotation = Quaternion.Euler(0, 180, 0);
            Primitive("Left rail", PrimitiveType.Cube, new Vector3(-.054f, 0, 0),
                new Vector3(.002f, height, .017f), rim);
            Primitive("Right rail", PrimitiveType.Cube, new Vector3(.054f, 0, 0),
                new Vector3(.002f, height, .017f), rim);
            Primitive("Top rail", PrimitiveType.Cube, new Vector3(0, .034f, 0),
                new Vector3(width, .003f, .018f), rim);
            Primitive("J-card spine fold", PrimitiveType.Cube, new Vector3(0, -.0342f, .0025f),
                new Vector3(.104f, .0004f, .015f), paper);

            cassetteLid = Child(sleeve, "Cassette Case Lid");
            cassetteLid.localPosition = new Vector3(0, -height * .5f, -.008f);
            Primitive("Clear lid", PrimitiveType.Quad, new Vector3(0, height * .5f, -.0015f),
                new Vector3(width, height, 1), clear, cassetteLid);
            Primitive("Lid top edge", PrimitiveType.Cube, new Vector3(0, height-.0011f, 0),
                new Vector3(width, .0022f, .005f), rim, cassetteLid);
            foreach (float side in new[] { -.054f, .054f })
                Primitive("Lid side edge", PrimitiveType.Cube, new Vector3(side, height * .5f, 0),
                    new Vector3(.002f, height, .005f), rim, cassetteLid);
            cover = Primitive("Cover", PrimitiveType.Quad, new Vector3(0, height * .5f, .00165f),
                new Vector3(.065f, .104f, 1), VinylAssets.Cover, cassetteLid);
            cover.transform.localRotation = Quaternion.Euler(0, 0, 90);
            Primitive("J-card front paper", PrimitiveType.Cube, new Vector3(0, height * .5f, .0020f),
                new Vector3(.104f, .065f, .00030f), paper, cassetteLid);
            Primitive("Cassette pocket", PrimitiveType.Cube, new Vector3(0, .002f, .008f),
                new Vector3(width, .004f, .016f), rim, cassetteLid);

            Quaternion backPrintRotation = Quaternion.Euler(0, 180, 0) * Quaternion.Euler(0, 0, -90);
            cassetteBackPrint = Primitive("J-card rear artwork", PrimitiveType.Quad, new Vector3(0, 0, .00725f),
                new Vector3(.065f, .104f, 1), VinylAssets.Cover);
            cassetteBackPrint.transform.localRotation = backPrintRotation;
            Renderer shade = Primitive("J-card track-list shading", PrimitiveType.Quad, new Vector3(0, 0, .00755f),
                new Vector3(.065f, .104f, 1), CassetteAssets.TrackListShade);
            shade.transform.localRotation = backPrintRotation;
            if (inspected)
            {
                Primitive("Inside J-card paper", PrimitiveType.Quad, new Vector3(0, 0, .0057f),
                    new Vector3(.104f, .065f, 1), paper);
                insideCover = Primitive("J-card inside", PrimitiveType.Quad, new Vector3(0, 0, .0053f),
                    new Vector3(.104f, .065f, 1), VinylAssets.Cover);
                cassetteTape = CassetteAssets.CreateTape(cassetteLid, "Cassette");
                cassetteTape.localPosition = new Vector3(0, height * .5f, .009f);
                cassetteTape.localRotation = Quaternion.Euler(180, 0, 0) * Quaternion.Euler(0, 180, 180);
            }
            return shellBack;
        }

        internal void ConfigureInspectionAnchors(InspectUIAnchors anchors)
        {
            if (anchors == null)
                return;
            inspectionAnchors = anchors;
            recordOpen = Child(sleeve, "Open Anchor");
            recordOpen.localPosition = format switch
            {
                AlbumPhysicalFormat.Cassette => new Vector3(0, .057f, -.011f),
                AlbumPhysicalFormat.EightTrack => new Vector3(-.067f, 0f, -.012f),
                _ => new Vector3(-.19f, 0, -.009f)
            };
            if (IsCassette)
            {
                cassetteClose = Child(sleeve, "Close Anchor");
                cassetteClose.localPosition = new Vector3(.073f, 0, -.011f);
            }
            recordPlay = Child(slide != null ? slide : sleeve, "Play Anchor");
            recordPlay.localPosition = format switch
            {
                AlbumPhysicalFormat.Cassette => new Vector3(.075f, -.063f, -.012f),
                AlbumPhysicalFormat.EightTrack => new Vector3(.067f, -.048f, -.012f),
                _ => new Vector3(0, -.185f, -.009f)
            };
        }

        internal void ResizePlacementPreview(float scale)
        {
            if (placedCollider != null && IsUsingSleeve && sleeve.localScale.x != scale)
                sleeve.localScale = Vector3.one * scale;
        }

        private void BuildCassetteSpine()
        {
            var rotation = Quaternion.LookRotation(Vector3.up, Vector3.back);
            // The printed label sits just outside the clear hinge edge.
            Vector3 center = new Vector3(0, -.0359f, .0005f);
            Renderer label = Primitive("Black spine label", PrimitiveType.Quad, center,
                new Vector3(.104f, .017f, 1f), VinylAssets.Cover);
            label.transform.localRotation = rotation;
            var ink = new MaterialPropertyBlock();
            ink.SetColor(BaseColor, new Color32(12, 12, 12, 255));
            label.SetPropertyBlock(ink);

            cassetteSpineTitle = BuildSpineLine("Spine Title", center, rotation, 5.1f, 2.4f,
                new Color32(255, 255, 255, 255));
            cassetteSpineArtist = BuildSpineLine("Spine Artist", center + Vector3.forward * .0043f,
                rotation, 3.2f, 1.8f, new Color32(218, 218, 218, 255));
        }

        private TextMeshPro BuildSpineLine(string name, Vector3 position, Quaternion rotation,
            float size, float minimumSize, Color32 color)
        {
            Transform line = Child(sleeve, name);
            line.SetLocalPositionAndRotation(position + Vector3.down * .00035f, rotation);
            line.localScale = Vector3.one * .01f;
            var text = line.gameObject.AddComponent<TextMeshPro>();
            if (tracks.font != null)
                text.font = tracks.font;
            text.rectTransform.sizeDelta = new Vector2(9.8f, .78f);
            text.alignment = TextAlignmentOptions.Center;
            text.color = color;
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = minimumSize;
            text.fontSizeMax = size;
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            ConfigureRenderer(text.renderer);
            return text;
        }

        private void SetCassetteSpine(string title, string artist)
        {
            cassetteSpineTitle.text = SpineText(title);
            cassetteSpineArtist.text = SpineText(artist);
            Vector3 position = cassetteSpineTitle.transform.localPosition;
            position.z = cassetteSpineArtist.text.Length == 0 ? .0005f : -.0028f;
            cassetteSpineTitle.transform.localPosition = position;
        }

        private static string SpineText(string value) =>
            value?.Replace('\r', ' ').Replace('\n', ' ').Trim() ?? string.Empty;

        internal void SetSpineTitle(string title)
        {
            if (spineTitle == null)
            {
                Transform spine = Child(sleeve, "Spine Title");
                spine.localPosition = new Vector3(-.1591f, 0, 0);
                spine.localRotation = Quaternion.LookRotation(Vector3.right, Vector3.up) * Quaternion.Euler(0, 0, 90);
                spine.localScale = Vector3.one * .01f;
                spineTitle = spine.gameObject.AddComponent<TextMeshPro>();
                if (tracks.font != null)
                    spineTitle.font = tracks.font;
                spineTitle.rectTransform.sizeDelta = new Vector2(29, .72f);
                spineTitle.alignment = TextAlignmentOptions.Center;
                spineTitle.color = new Color32(40, 37, 32, 255);
                spineTitle.fontSize = 4.6f;
                spineTitle.richText = false;
                spineTitle.textWrappingMode = TextWrappingModes.NoWrap;
                spineTitle.overflowMode = TextOverflowModes.Ellipsis;
                ConfigureRenderer(spineTitle.renderer);
            }
            spineTitle.text = title ?? string.Empty;
        }

        internal void ConfigureWorldModels(params GameObject[] nativeModels)
        {
            nativeWorldModels = nativeModels;
            originalWorldModelActive = new bool[nativeModels.Length];
        }

        internal void ConfigurePlacedCollider(BoxCollider collider, Vector3 center)
        {
            if (collider == null)
                return;
            placedCollider = collider;
            placedCenter = center;
        }

        internal void Show(Texture artwork, string trackList, bool resetSlide, string albumTitle, string albumArtist)
        {
            if (!IsUsingSleeve || !ReferenceEquals(displayedArtwork, artwork))
            {
                displayedArtwork = artwork;
                ApplyArtwork();
            }
            tracks.text = trackList ?? string.Empty;
            if (IsCassette)
            {
                SetCassetteSpine(albumTitle, albumArtist);
                CassetteAssets.SetTapeTitle(cassetteTape, albumTitle);
            }

            if (resetSlide)
                ResetSlide();
            bool alreadyShowing = IsUsingSleeve;
            for (int i = 0; i < replacedRenderers.Length; i++)
            {
                Renderer renderer = replacedRenderers[i];
                if (renderer == null)
                    continue;
                if (!alreadyShowing)
                    originalEnabled[i] = renderer.enabled;
                renderer.enabled = false;
            }
            HideWorldModels(saveState: !alreadyShowing);
            if (alreadyShowing)
                return;

            if (inspectionAnchors != null)
            {
                originalOpen = inspectionAnchors.Open;
                originalClose = inspectionAnchors.Close;
                originalPlay = inspectionAnchors.Play;
                inspectionAnchors.Open = recordOpen;
                inspectionAnchors.Close = cassetteClose != null ? cassetteClose : recordOpen;
                inspectionAnchors.Play = recordPlay;
            }
            if (placedCollider != null)
            {
                originalColliderCenter = placedCollider.center;
                originalColliderSize = placedCollider.size;
                placedCollider.center = placedCenter;
                placedCollider.size = format switch
                {
                    AlbumPhysicalFormat.Cassette => new Vector3(CassetteAssets.CaseWidth, CassetteAssets.CaseDepth, CassetteAssets.CaseHeight),
                    AlbumPhysicalFormat.EightTrack => new Vector3(EightTrackAssets.Width, EightTrackAssets.Thickness, EightTrackAssets.Length),
                    _ => new Vector3(SleeveSize, .009f, SleeveSize)
                };
            }
            sleeve.gameObject.SetActive(true);
        }

        internal void Clear()
        {
            if (!IsUsingSleeve)
                return;

            sleeve.gameObject.SetActive(false);
            if (inspectionAnchors != null)
            {
                inspectionAnchors.Open = originalOpen;
                inspectionAnchors.Close = originalClose;
                inspectionAnchors.Play = originalPlay;
            }
            if (placedCollider != null)
            {
                placedCollider.center = originalColliderCenter;
                placedCollider.size = originalColliderSize;
            }
            displayedArtwork = null;
            cover.SetPropertyBlock(null);
            if (insideCover != null)
                insideCover.SetPropertyBlock(null);
            if (cassetteBackPrint != null)
                cassetteBackPrint.SetPropertyBlock(null);
            if (vinyl != null)
                vinyl.SetPropertyBlock(null, 1);
            tracks.text = string.Empty;
            for (int i = 0; i < replacedRenderers.Length; i++)
                if (replacedRenderers[i] != null)
                    replacedRenderers[i].enabled = originalEnabled[i];
            if (nativeWorldModels != null)
                for (int i = 0; i < nativeWorldModels.Length; i++)
                    if (nativeWorldModels[i] != null)
                        nativeWorldModels[i].SetActive(originalWorldModelActive[i]);
            ResetSlide();
        }

        internal void SetOpen(bool value)
        {
            if (IsUsingSleeve)
                open = value;
        }

        private void Update()
        {
            if (!IsUsingSleeve || (slide == null && cassetteLid == null && cartridgePivot == null))
                return;

            float target = open ? 1f : 0f;
            if (slideProgress == target)
                return;

            slideProgress = Mathf.MoveTowards(slideProgress, target, Time.unscaledDeltaTime / SlideDuration);
            // SmoothStep matches the prototype's two eased position keys.
            if (cassetteLid != null)
                cassetteLid.localRotation = Quaternion.Euler(-Mathf.SmoothStep(0, 165f, slideProgress), 0, 0);
            else if (cartridgePivot != null)
                cartridgePivot.localRotation = Quaternion.Euler(0, Mathf.SmoothStep(0, 180f, slideProgress), 0);
            else
                slide.localPosition = Vector3.right * Mathf.SmoothStep(0, SlideDistance, slideProgress);
        }

        private void HideWorldModels(bool saveState)
        {
            if (nativeWorldModels == null)
                return;

            for (int i = 0; i < nativeWorldModels.Length; i++)
            {
                GameObject model = nativeWorldModels[i];
                if (model == null)
                    continue;
                if (saveState)
                    originalWorldModelActive[i] = model.activeSelf;
                if (model.activeSelf)
                    model.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (!IsUsingSleeve)
                return;

            HideWorldModels(saveState: false);
            ApplyArtwork();
        }

        private void ApplyArtwork()
        {
            coverProperties ??= new MaterialPropertyBlock();
            Texture artwork = displayedArtwork != null ? displayedArtwork : fallback != null ? fallback : Texture2D.whiteTexture;
            coverProperties.SetTexture(BaseMap, artwork);
            if (IsCassette)
            {
                float artworkAspect = artwork.width / (float)artwork.height;
                ApplyCassettePrint(cover, artworkAspect);
                ApplyCassettePrint(cassetteBackPrint, artworkAspect);
                if (insideCover != null)
                    ApplyCassettePrint(insideCover, artworkAspect);
            }
            else if (IsEightTrack)
            {
                ApplyCassettePrint(cover, artwork.width / (float)artwork.height);
            }
            else
            {
                cover.SetPropertyBlock(coverProperties);
            }

            if (vinyl != null)
            {
                coverProperties.SetTexture(BaseMap, displayedArtwork != null ? displayedArtwork : Texture2D.whiteTexture);
                coverProperties.SetColor(BaseColor, displayedArtwork != null ? Color.white : new Color32(55, 59, 65, 255));
                vinyl.SetPropertyBlock(coverProperties, 1);
                coverProperties.Clear();
            }
        }

        private void ApplyCassettePrint(Renderer print, float artworkAspect)
        {
            Vector3 size = print.transform.localScale;
            print.GetComponent<MeshFilter>().sharedMesh = CassetteAssets.GetInsertPrintMesh(artworkAspect, size.x / size.y);
            print.SetPropertyBlock(coverProperties);
        }

        private void OnDisable()
        {
            ResetSlide();
        }

        private void OnDestroy()
        {
            Clear();
            if (sleeve != null)
                Destroy(sleeve.gameObject);
        }

        private void ResetSlide()
        {
            open = false;
            slideProgress = 0;
            if (cassetteLid != null)
                cassetteLid.localRotation = Quaternion.identity;
            if (cartridgePivot != null)
                cartridgePivot.localRotation = Quaternion.identity;
            if (slide != null)
                slide.localPosition = Vector3.zero;
        }

        private Renderer Primitive(string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material, Transform parent = null)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.layer = sleeve.gameObject.layer;
            part.transform.SetParent(parent != null ? parent : sleeve, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var collider = part.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            ConfigureRenderer(renderer);
            return renderer;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name) { layer = parent.gameObject.layer }.transform;
            child.SetParent(parent, false);
            return child;
        }

        private static void ConfigureRenderer(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    internal static class RecordAlbumPatches
    {
        private static readonly AccessTools.FieldRef<AlbumBox, Renderer> CoverRenderer =
            AccessTools.FieldRefAccess<AlbumBox, Renderer>("coverRenderer");
        private static readonly AccessTools.FieldRef<AlbumBox, Renderer> DiscRenderer =
            AccessTools.FieldRefAccess<AlbumBox, Renderer>("cdRenderer");
        private static readonly AccessTools.FieldRef<AlbumBox, TMP_Text> TrackList =
            AccessTools.FieldRefAccess<AlbumBox, TMP_Text>("trackListText");
        private static readonly AccessTools.FieldRef<AlbumBox, TMP_Text> TitleText =
            AccessTools.FieldRefAccess<AlbumBox, TMP_Text>("titleText");
        private static readonly AccessTools.FieldRef<AlbumBox, Texture2D> NullCover =
            AccessTools.FieldRefAccess<AlbumBox, Texture2D>("nullCover");

        private static readonly AccessTools.FieldRef<BoxInspector, InspectPositions> AlbumPositions =
            AccessTools.FieldRefAccess<BoxInspector, InspectPositions>("albumBoxPositions");
        private const float InspectionDistance = .63f;
        private static readonly AccessTools.FieldRef<BoxInspector, AlbumBox> InspectorAlbumBox =
            AccessTools.FieldRefAccess<BoxInspector, AlbumBox>("albumBox");
        private static readonly AccessTools.FieldRef<BoxInspector, Quaternion> InitialInspectionRotation =
            AccessTools.FieldRefAccess<BoxInspector, Quaternion>("initialAngle");
        private static readonly AccessTools.FieldRef<BoxInspector, Coroutine> InspectionMove =
            AccessTools.FieldRefAccess<BoxInspector, Coroutine>("m_boxMoveRoutine");

        internal static void RefreshInspectedAlbum(BoxInspector inspector, AlbumData album)
        {
            if (InspectionMove(inspector) != null)
            {
                inspector.StopCoroutine(InspectionMove(inspector));
                InspectionMove(inspector) = null;
            }
            inspector.SetHeldMedia(album);
            if (AlbumPositions(inspector) is InspectPositions positions)
                inspector.BoxHolder.localPosition = positions.InspectionPosition;
            inspector.BoxHolder.localRotation = InitialInspectionRotation(inspector);
            ApplyInspectionPose(inspector, InspectorAlbumBox(inspector));
        }


        private static Quaternion CassetteFrontPose(BoxInspector inspector, Quaternion fallback, bool portrait)
        {
            Quaternion front = AlbumPositions(inspector)?.OpenPosition?.localRotation ?? fallback;
            // The sleeve is turned 180 degrees around Y within the holder.
            return portrait ? front * Quaternion.Euler(0, 0, 90) : front;
        }
        private static bool loggedFailure;

        internal static void Release()
        {
            foreach (var view in Resources.FindObjectsOfTypeAll<RecordSleeveView>())
            {
                view.Clear();
                Object.Destroy(view);
            }
            VinylAssets.Release();
            loggedFailure = false;
        }

        private static void Sync(AlbumBox box, AlbumData data, bool resetSlide)
        {
            AlbumPhysicalFormat format = AlbumFormats.Of(data);
            var view = RecordSleeveView.FindForFormat(box, format);
            if (format == AlbumPhysicalFormat.CD)
                return;

            try
            {
                TMP_Text nativeTracks = TrackList(box);
                if (view == null)
                {
                    Renderer nativeCover = CoverRenderer(box);
                    Renderer nativeDisc = DiscRenderer(box);
                    if (nativeCover == null || nativeDisc == null)
                        return;

                    // The cover is nested inside the animated front half. Collect its whole
                    // case and disc branches, leaving native controls, anchors and stack alone.
                    var renderers = new HashSet<Renderer>();
                    AddCaseBranch(box.transform, nativeCover.transform, renderers);
                    AddCaseBranch(box.transform, nativeDisc.transform, renderers);
                    TMP_Text nativeTitle = TitleText(box);
                    if (nativeTitle != null)
                        AddCaseBranch(box.transform, nativeTitle.transform, renderers);
                    if (nativeTracks != null)
                        AddCaseBranch(box.transform, nativeTracks.transform, renderers);
                    Renderer[] extra = ExtraRenderers(box);
                    if (extra != null)
                        foreach (Renderer renderer in extra)
                            if (renderer != null)
                                AddCaseBranch(box.transform, renderer.transform, renderers);

                    // The original sleeve is modeled in metres. Place its center on the
                    // inspection pivot so turning it over keeps the model in frame.
                    view = box.gameObject.AddComponent<RecordSleeveView>();
                    view.Build(box.transform, Vector3.zero, Quaternion.Euler(0, 180, 0), 1f,
                        renderers.ToArray(), nativeTracks, NullCover(box), includeRecord: true, format);
                    view.ConfigureInspectionAnchors(box.GetComponent<InspectUIAnchors>());
                }

                view.Show(MediaTextureCache.GetCoverArt(data), nativeTracks?.text, resetSlide, data.DisplayName, data.Artist);
            }
            catch (Exception error)
            {
                HandleFailure(view, error);
            }
        }

        internal static void HandleFailure(RecordSleeveView view, Exception error)
        {
            if (view != null)
            {
                view.Clear();
                Object.Destroy(view);
            }
            if (!loggedFailure)
            {
                loggedFailure = true;
                MelonLoader.MelonLogger.Warning($"MusicEX kept the stock CD case because the custom album could not be shown: {error}");
            }
        }

        private static readonly AccessTools.FieldRef<AlbumBox, Renderer[]> ExtraRenderers =
            AccessTools.FieldRefAccess<AlbumBox, Renderer[]>("extraArtRenderers");

        private static void AddCaseBranch(Transform owner, Transform source, HashSet<Renderer> renderers)
        {
            while (source.parent != null && source.parent != owner)
                source = source.parent;

            if (source.parent == owner)
                renderers.UnionWith(source.GetComponentsInChildren<Renderer>(true));
        }

        [HarmonyPatch(typeof(AlbumBox), nameof(AlbumBox.ApplyData))]
        private static class ApplyAlbumPatch
        {
            private static void Postfix(AlbumBox __instance, AlbumData data)
            {
                Sync(__instance, data, resetSlide: true);
            }
        }

        [HarmonyPatch(typeof(AlbumBox), "HandleMetadataReady")]
        private static class MetadataPatch
        {
            private static void Postfix(AlbumBox __instance, AlbumData data)
            {
                Sync(__instance, data, resetSlide: false);
            }
        }

        [HarmonyPatch(typeof(AlbumBox), "HandleCoverArtReady")]
        private static class ArtworkPatch
        {
            private static void Postfix(AlbumBox __instance, AlbumData data)
            {
                Sync(__instance, data, resetSlide: false);
            }
        }

        private static RecordSleeveView ActiveSleeve(BoxInspector inspector, AlbumBox box)
        {
            if (!inspector.IsHoldingAlbum || box == null)
                return null;

            return RecordSleeveView.FindActive(box);
        }

        [HarmonyPatch(typeof(BoxInspector), "ViewInternal")]
        private static class InspectionPosePatch
        {
            private static void Postfix(BoxInspector __instance, AlbumBox ___albumBox) =>
                ApplyInspectionPose(__instance, ___albumBox);
        }

        private static void ApplyInspectionPose(BoxInspector inspector, AlbumBox albumBox)
        {
            var view = ActiveSleeve(inspector, albumBox);
            if (view == null)
                return;
            Vector3 position = inspector.BoxHolder.localPosition;
            position.z = view.Format == AlbumPhysicalFormat.Vinyl ? InspectionDistance : .32f;
            inspector.BoxHolder.localPosition = position;
            if (view.Format == AlbumPhysicalFormat.Cassette)
                inspector.BoxHolder.localRotation = CassetteFrontPose(inspector, inspector.BoxHolder.localRotation, portrait: true);
            else if (view.Format == AlbumPhysicalFormat.EightTrack)
                inspector.BoxHolder.localRotation = CassetteFrontPose(inspector, inspector.BoxHolder.localRotation, portrait: false);
        }

        [HarmonyPatch(typeof(BoxInspector), "StartBoxLerp")]
        private static class InspectionTransitionPatch
        {
            private static void Prefix(BoxInspector __instance, AlbumBox ___albumBox, ref Vector3 targetPos, ref Quaternion targetRot)
            {
                var view = ActiveSleeve(__instance, ___albumBox);
                if (view == null)
                    return;
                if (view.Format == AlbumPhysicalFormat.Cassette)
                {
                    targetPos.x = 0f;
                    if (!__instance.IsBoxOpen)
                        targetPos.y += .029f;
                    targetPos.z = .32f;
                    targetRot = CassetteFrontPose(__instance, targetRot, portrait: __instance.IsBoxOpen);
                    return;
                }

                if (view.Format == AlbumPhysicalFormat.EightTrack)
                {
                    targetPos.x = 0f;
                    targetPos.z = .32f;
                    targetRot = CassetteFrontPose(__instance, targetRot, portrait: false);
                    return;
                }

                // Close starts with the box already open. Offset Open to center the
                // combined silhouette of the sleeve and the extended record.
                targetPos.x = __instance.IsBoxOpen ? 0f : -.118f;
                targetPos.z = InspectionDistance;
            }
        }

        [HarmonyPatch(typeof(BoxInspector), nameof(BoxInspector.ApplyCarryPose), new[] { typeof(IMediaItem) })]
        private static class CarryPosePatch
        {
            private static void Postfix(BoxInspector __instance, IMediaItem item)
            {
                if (item is not AlbumData album)
                    return;
                switch (AlbumFormats.Of(album))
                {
                    case AlbumPhysicalFormat.Vinyl:
                        __instance.BoxHolder.localPosition = new Vector3(.24f, -.205f, .54f);
                        break;
                    case AlbumPhysicalFormat.Cassette:
                    case AlbumPhysicalFormat.EightTrack:
                        __instance.BoxHolder.localPosition = new Vector3(.15f, -.13f, .29f);
                        break;
                }
            }
        }

        [HarmonyPatch(typeof(BoxInspector), "get_ActiveAnimator")]
        private static class NativeCaseAnimatorPatch
        {
            private static void Postfix(AlbumBox ___albumBox, BoxInspector __instance, ref Animator __result)
            {
                if (ActiveSleeve(__instance, ___albumBox) != null)
                    __result = null;
            }
        }

        [HarmonyPatch(typeof(BoxInspector), nameof(BoxInspector.OpenBox))]
        private static class OpenPatch
        {
            private static void Postfix(AlbumBox ___albumBox, BoxInspector __instance)
            {
                ActiveSleeve(__instance, ___albumBox)?.SetOpen(true);
            }
        }

        [HarmonyPatch(typeof(BoxInspector), nameof(BoxInspector.CloseBox))]
        private static class ClosePatch
        {
            private static void Postfix(AlbumBox ___albumBox, BoxInspector __instance)
            {
                ActiveSleeve(__instance, ___albumBox)?.SetOpen(false);
            }
        }
    }
}
