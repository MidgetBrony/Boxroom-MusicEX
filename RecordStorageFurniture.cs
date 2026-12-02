using HarmonyLib;
using SteamShelf.Media;
using SteamShelf.Materials;
using SteamShelf.Placeables;
using SteamShelf.PlayerTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    internal static class RecordStorageFurniture
    {
        internal const string BoxId = "MidgetBrony.MusicEX.RecordBox";
        internal const string PlayerId = "MidgetBrony.MusicEX.RecordPlayer";
        internal const string BlackPlayerId = "MidgetBrony.MusicEX.RecordPlayer.Black";
        internal const string ShelfId = "MidgetBrony.MusicEX.RecordShelf";

        internal const string EightTrackPlayerId = "MidgetBrony.MusicEX.EightTrackPlayer";
        internal const string CassettePlayerId = "MidgetBrony.MusicEX.CassettePlayer";
        internal const string CassetteBoxId = "MidgetBrony.MusicEX.CassetteBox";
        internal const string CassetteShelfId = "MidgetBrony.MusicEX.CassetteShelf";

        private static readonly Color Walnut = new Color32(107, 68, 44, 255);
        private static readonly Color DarkWood = new Color32(70, 43, 32, 255);
        private static readonly Color Teal = new Color32(54, 100, 101, 255);
        private static readonly Color Brass = new Color32(174, 127, 63, 255);
        private static PlaceableData recordBox;
        private static PlaceableData recordShelf;
        private static PlaceableData recordPlayer;
        private static PlaceableData blackRecordPlayer;
        private static PlaceableData cassettePlayer;
        private static PlaceableData eightTrackPlayer;
        private static PlaceableData cassetteBox;
        private static PlaceableData cassetteShelf;
        private static PlaceableData[] catalogue;
        private static PlaceableManager attachedManager;
        private static Sprite boxIcon;
        private static Sprite shelfIcon;
        private static Sprite playerIcon;
        private static Sprite blackPlayerIcon;
        private static Sprite cassettePlayerIcon;
        private static Sprite cassetteBoxIcon;
        private static Sprite cassetteShelfIcon;
        private static Material walnutMaterial;
        private static Material darkMaterial;
        private static Material tealMaterial;
        private static Material brassMaterial;
        private static readonly Dictionary<Vector3, Mesh> panelMeshes = new();

        internal static void Register()
        {
            recordBox = MakeData(BoxId, "Record Box", "Open crate for nine full-size vinyl albums. Fits on furniture or the floor.", PlacementType.Prop);
            recordShelf = MakeData(ShelfId, "Record Shelf", "Two rows for 36 full-size vinyl albums. Records only.", PlacementType.Furniture);
            recordPlayer = MakePlayerData(PlayerId, "Record Player (White)");
            blackRecordPlayer = MakePlayerData(BlackPlayerId, "Record Player (Black)");
            cassettePlayer = MakeData(CassettePlayerId, "Cassette-Corder", "Plays MusicEX cassette albums. Fits on furniture or the floor.", PlacementType.Prop);
            cassettePlayer.BakedPrefabComponents = new[] { nameof(Interactable_Radio) };
            cassetteBox = MakeData(CassetteBoxId, "Cassette Box", "Tabletop storage for eight cassette albums.", PlacementType.Prop);
            cassetteShelf = MakeData(CassetteShelfId, "Cassette Shelf", "Two rows for 24 cassette albums.", PlacementType.Furniture);
            eightTrackPlayer = MakeData(EightTrackPlayerId, "8-Track Stereo Player",
                "Plays 8-track cartridges. Deck by odessey and cartridge by TampaJoey (CC Attribution).", PlacementType.Prop);
            eightTrackPlayer.BakedPrefabComponents = new[] { nameof(Interactable_Radio) };
            catalogue = new[] { recordBox, recordShelf, recordPlayer, blackRecordPlayer, cassettePlayer, cassetteBox, cassetteShelf };
            PlaceableManager.PlaceableDataLoaded += AddToLoadedCatalogue;
            AddToLoadedCatalogue();
        }

        internal static void RefreshCatalogue() => AddToLoadedCatalogue();

        internal static void CheckCatalogue()
        {
            if (attachedManager == null)
                AddToLoadedCatalogue();
        }

        private static void AddToLoadedCatalogue()
        {
            if (!Singleton<PlaceableManager>.HasInstance(out var manager) || !manager.HasLoadedData)
                return;
            AddItems(manager.AllPlaceables);
            List<PlaceableData> mods = manager.GetLoadedModPlaceables();
            AddItems(mods);
            if (mods != null && catalogue.All(mods.Contains))
            {
                attachedManager = manager;
                MelonLoader.MelonLogger.Msg("MusicEX registered record and cassette players and storage in the Mods catalogue.");
            }
        }

        private static void AddItems(List<PlaceableData> items)
        {
            if (items == null)
                return;
            foreach (PlaceableData item in catalogue)
                if (item != null && !items.Any(entry => entry != null && entry.ID == item.ID))
                    items.Add(item);
            if (EightTrackUnlock.IsUnlocked && eightTrackPlayer != null
                && !items.Any(entry => entry != null && entry.ID == EightTrackPlayerId))
                items.Add(eightTrackPlayer);
        }

        internal static void Release()
        {
            PlaceableManager.PlaceableDataLoaded -= AddToLoadedCatalogue;
            attachedManager = null;
            if (Singleton<PlaceableManager>.HasInstance(out var manager))
            {
                manager.AllPlaceables.RemoveAll(catalogue.Contains);
                manager.GetLoadedModPlaceables()?.RemoveAll(catalogue.Contains);
                manager.AllPlaceables.Remove(eightTrackPlayer);
                manager.GetLoadedModPlaceables()?.Remove(eightTrackPlayer);
            }
            foreach (PlaceableData item in catalogue)
                Object.Destroy(item);
            Object.Destroy(eightTrackPlayer);
            EightTrackAssets.Release();
            RecordPlayerPlayback.Release();
            RecordPlayerAssets.Release();
            CassetteAssets.Release();
            ReleaseIcon(boxIcon);
            ReleaseIcon(shelfIcon);
            ReleaseIcon(playerIcon);
            ReleaseIcon(blackPlayerIcon);
            ReleaseIcon(cassettePlayerIcon);
            ReleaseIcon(cassetteBoxIcon);
            ReleaseIcon(cassetteShelfIcon);
            Object.Destroy(walnutMaterial);
            Object.Destroy(darkMaterial);
            Object.Destroy(tealMaterial);
            Object.Destroy(brassMaterial);
            foreach (Mesh mesh in panelMeshes.Values)
                Object.Destroy(mesh);
            panelMeshes.Clear();
        }

        private static void ReleaseIcon(Sprite icon)
        {
            if (icon == null)
                return;
            Object.Destroy(icon.texture);
            Object.Destroy(icon);
        }

        private static PlaceableData MakeData(string id, string name, string description, PlacementType placementType)
        {
            var data = ScriptableObject.CreateInstance<PlaceableData>();
            data.ID = id;
            data.DisplayName = name;
            data.DisplayDescription = description;
            data.IsLoadedFromMod = true;
            data.PlacementType = placementType;
            data.BakedPrefabComponents = new[] { nameof(Shelf), nameof(PlaceableMediaContainer) };
            data.SetToolType(EToolType.Placeable);
            return data;
        }

        private static PlaceableData MakePlayerData(string id, string name)
        {
            var data = MakeData(id, name, "Paintable turntable for MusicEX vinyl albums. Fits on furniture or the floor.", PlacementType.Prop);
            data.BakedPrefabComponents = new[] { nameof(Interactable_Radio), nameof(PlaceablePainter) };
            return data;
        }

        private static Material MakeMaterial(string name, Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, color = color };
            material.SetFloat("_Smoothness", .16f);
            return material;
        }

        private static GameObject MakeFurniture(PlaceableData data)
        {
            if (walnutMaterial == null)
            {
                walnutMaterial = MakeMaterial("MusicEX walnut", Walnut);
                darkMaterial = MakeMaterial("MusicEX dark wood", DarkWood);
                tealMaterial = MakeMaterial("MusicEX teal", Teal);
                brassMaterial = MakeMaterial("MusicEX brass", Brass);
            }

            var root = new GameObject(data.DisplayName) { layer = LayerMask.NameToLayer("Prop"), tag = "Prop" };
            root.SetActive(false);
            root.AddComponent<PlacementTag>().PlaceableData = data;
            switch (data.ID)
            {
                case BoxId: BuildBox(root.transform); break;
                case ShelfId: BuildShelf(root.transform); break;
                case CassetteBoxId: BuildCassetteStorage(root.transform, shelf: false); break;
                case CassetteShelfId: BuildCassetteStorage(root.transform, shelf: true); break;
            }
            // Native Shelf owns row initialization, pick-up, sort and slot save data.
            root.AddComponent<Shelf>();
            RecordPlayerAssets.ConfigurePainter(root,
                root.GetComponentsInChildren<MeshRenderer>(true).Where(renderer => renderer.sharedMaterial != brassMaterial),
                MaterialData.MaterialSurfaceType.FurniturePaint | MaterialData.MaterialSurfaceType.FurnitureWood
                    | MaterialData.MaterialSurfaceType.FurnitureFabric);
            root.SetActive(true);
            return root;
        }

        private static void BuildBox(Transform root)
        {
            Board(root, "Base", new Vector3(0, .011f, 0), new Vector3(.368f, .022f, .382f), darkMaterial);
            Board(root, "Left Side", new Vector3(-.173f, .116f, 0), new Vector3(.022f, .2f, .382f), walnutMaterial);
            Board(root, "Right Side", new Vector3(.173f, .116f, 0), new Vector3(.022f, .2f, .382f), walnutMaterial);
            Board(root, "Back", new Vector3(0, .137f, .180f), new Vector3(.326f, .23f, .022f), walnutMaterial);
            Board(root, "Front", new Vector3(0, .074f, -.180f), new Vector3(.326f, .105f, .022f), tealMaterial);
            Board(root, "Nameplate", new Vector3(0, .078f, -.192f), new Vector3(.108f, .033f, .003f), brassMaterial, solid: false);
            AddRow(root, "Record Box Slots", new Vector3(0, .022f, 0), 90, 9);
        }

        private static void BuildShelf(Transform root)
        {
            const float width = .70f;
            Board(root, "Plinth", new Vector3(0, .029f, 0), new Vector3(width, .058f, .365f), darkMaterial);
            Board(root, "Left Post", new Vector3(-.338f, .449f, 0), new Vector3(.024f, .898f, .365f), walnutMaterial);
            Board(root, "Right Post", new Vector3(.338f, .449f, 0), new Vector3(.024f, .898f, .365f), walnutMaterial);
            Board(root, "Top", new Vector3(0, .888f, 0), new Vector3(.652f, .020f, .365f), walnutMaterial);
            Board(root, "Lower Deck", new Vector3(0, .106f, 0), new Vector3(.652f, .022f, .349f), walnutMaterial);
            Board(root, "Upper Deck", new Vector3(0, .492f, 0), new Vector3(.652f, .022f, .349f), walnutMaterial);
            Board(root, "Back Panel", new Vector3(0, .465f, .174f), new Vector3(.652f, .83f, .016f), tealMaterial);
            Board(root, "Lower Trim", new Vector3(0, .105f, -.176f), new Vector3(.652f, .012f, .005f), brassMaterial, solid: false);
            Board(root, "Upper Trim", new Vector3(0, .491f, -.176f), new Vector3(.652f, .012f, .005f), brassMaterial, solid: false);
            AddRow(root, "Lower Record Row", new Vector3(0, .117f, 0), 0, 18);
            AddRow(root, "Upper Record Row", new Vector3(0, .503f, 0), 0, 18);
        }

        private static void BuildCassetteStorage(Transform root, bool shelf)
        {
            int slots = shelf ? 12 : 8;
            float innerWidth = slots * .036f + .004f;
            float width = innerWidth + .024f;
            const float depth = .145f;
            float height = shelf ? .32f : .108f;
            Board(root, "Base", new Vector3(0, .011f, 0), new Vector3(width, .022f, depth), darkMaterial);
            float edge = (width - .012f) * .5f;
            Board(root, "Left side", new Vector3(-edge, height * .5f, 0), new Vector3(.012f, height, depth), walnutMaterial);
            Board(root, "Right side", new Vector3(edge, height * .5f, 0), new Vector3(.012f, height, depth), walnutMaterial);
            Board(root, "Back", new Vector3(0, height * .5f, .067f), new Vector3(innerWidth, height, .010f), darkMaterial);
            AddRow(root, "Cassette slots", new Vector3(0, .022f, -.003f), 0, slots, AlbumPhysicalFormat.Cassette);
            if (shelf)
            {
                Board(root, "Middle deck", new Vector3(0, .154f, 0), new Vector3(innerWidth, .014f, depth), darkMaterial);
                Board(root, "Top", new Vector3(0, .313f, 0), new Vector3(innerWidth, .014f, depth), walnutMaterial);
                AddRow(root, "Upper cassette slots", new Vector3(0, .161f, -.003f), 0, slots, AlbumPhysicalFormat.Cassette);
            }
            else
                Board(root, "Front lip", new Vector3(0, .027f, -.068f), new Vector3(innerWidth, .025f, .009f), tealMaterial);
        }

        private static void AddRow(Transform root, string name, Vector3 position, float yaw, int slots,
            AlbumPhysicalFormat format = AlbumPhysicalFormat.Vinyl)
        {
            var slotRoot = new GameObject(name) { layer = root.gameObject.layer };
            slotRoot.transform.SetParent(root, false);
            float height = format == AlbumPhysicalFormat.Cassette ? CassetteAssets.CaseWidth : .318f;
            float depth = format == AlbumPhysicalFormat.Cassette ? CassetteAssets.CaseHeight + .002f : .320f;
            slotRoot.transform.localPosition = position + Vector3.up * (height * .5f);
            slotRoot.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var collider = slotRoot.AddComponent<BoxCollider>();

            // Native spine cells use .036 m. The small margin keeps Floor stable.
            collider.size = new Vector3(.036f * slots + .001f, height, depth);
            var row = slotRoot.AddComponent<PlaceableMediaContainer>();
            AccessTools.Field(typeof(PlaceableMediaContainer), "acceptsMedia").SetValue(row, MediaAcceptFlags.CDs);
            row.RestrictPlacements(MediaPlacementFlags.Spine, MediaPlacement.Spine);
            slotRoot.AddComponent<RecordStorageRow>().Format = format;
        }

        private static void Board(Transform root, string name, Vector3 position, Vector3 size,
            Material material, bool solid = true)
        {
            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = name;
            board.transform.SetParent(root, false);
            board.transform.localPosition = position;
            board.transform.localScale = size;
            board.layer = root.gameObject.layer;
            board.GetComponent<Renderer>().sharedMaterial = material;
            if (material != brassMaterial)
            {
                var filter = board.GetComponent<MeshFilter>();
                filter.sharedMesh = GetPanelMesh(filter.sharedMesh, size);
            }
            if (!solid)
                board.GetComponent<Collider>().enabled = false;
        }

        private static Mesh GetPanelMesh(Mesh cube, Vector3 size)
        {
            if (panelMeshes.TryGetValue(size, out Mesh mesh))
                return mesh;
            mesh = Object.Instantiate(cube);
            mesh.name = "MusicEX shelf panel";
            var points = mesh.vertices;
            var normals = mesh.normals;
            var uv = new Vector2[points.Length];
            for (int i = 0; i < uv.Length; i++)
            {
                Vector3 point = Vector3.Scale(points[i], size);
                Vector3 normal = normals[i];
                Vector2 projection = Mathf.Abs(normal.y) > .5f ? new Vector2(point.x, point.z)
                    : Mathf.Abs(normal.x) > .5f ? new Vector2(point.z, point.y) : new Vector2(point.x, point.y);
                uv[i] = projection / .37f + Vector2.one * .5f;
            }
            mesh.uv = uv;
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            panelMeshes.Add(size, mesh);
            return mesh;
        }

        private static Sprite ReadIcon(string file)
        {
            using var stream = typeof(RecordStorageFurniture).Assembly.GetManifestResourceStream(
                "Boxroom_MusicEX.RecordAssets." + file);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.LoadImage(bytes.ToArray(), markNonReadable: true);
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
        }

        [HarmonyPatch(typeof(ModsPlaceableLoader), nameof(ModsPlaceableLoader.LoadPlaceableData))]
        private static class CataloguePatch
        {
            private static void Postfix(ref Task<List<PlaceableData>> __result) => __result = Append(__result);

            private static async Task<List<PlaceableData>> Append(Task<List<PlaceableData>> pending)
            {
                List<PlaceableData> items = await pending ?? new List<PlaceableData>();
                AddItems(items);
                return items;
            }
        }

        [HarmonyPatch(typeof(PlaceableManager), nameof(PlaceableManager.InstantiatePlaceableAsync))]
        private static class CreatePatch
        {
            private static bool Prefix(PlaceableData data, ref Task<GameObject> __result)
            {
                if (data?.ID is PlayerId or BlackPlayerId)
                {
                    __result = Task.FromResult(RecordPlayerAssets.Create(data));
                    return false;
                }
                if (data?.ID == EightTrackPlayerId)
                {
                    __result = Task.FromResult(EightTrackAssets.CreatePlayer(data));
                    return false;
                }
                if (data?.ID == CassettePlayerId)
                {
                    __result = Task.FromResult(CassetteAssets.CreatePlayer(data));
                    return false;
                }
                if (data?.ID is not (BoxId or ShelfId or CassetteBoxId or CassetteShelfId))
                    return true;
                __result = Task.FromResult(MakeFurniture(data));
                return false;
            }
        }

        [HarmonyPatch(typeof(PlaceableManager), nameof(PlaceableManager.GetSpriteAsync))]
        private static class IconPatch
        {
            private static bool Prefix(PlaceableData data, ref Task<Sprite> __result)
            {
                if (data?.ID == BoxId)
                    __result = Task.FromResult(boxIcon ??= ReadIcon("RecordBox.png"));
                else if (data?.ID == ShelfId)
                    __result = Task.FromResult(shelfIcon ??= ReadIcon("RecordShelf.png"));
                else if (data?.ID == PlayerId)
                    __result = Task.FromResult(playerIcon ??= ReadIcon("RecordPlayer.png"));
                else if (data?.ID == BlackPlayerId)
                    __result = Task.FromResult(blackPlayerIcon ??= ReadIcon("RecordPlayerBlack.png"));
                else if (data?.ID == EightTrackPlayerId)
                    __result = Task.FromResult(EightTrackAssets.GetIcon());
                else if (data?.ID == CassettePlayerId)
                    __result = Task.FromResult(cassettePlayerIcon ??= ReadIcon("CassettePlayer.png"));
                else if (data?.ID == CassetteBoxId)
                    __result = Task.FromResult(cassetteBoxIcon ??= ReadIcon("CassetteBox.png"));
                else if (data?.ID == CassetteShelfId)
                    __result = Task.FromResult(cassetteShelfIcon ??= ReadIcon("CassetteShelf.png"));
                else
                    return true;
                return false;
            }
        }
    }
}
