using HarmonyLib;
using SteamShelf.Media;
using SteamShelf.Media.Albums;
using SteamShelf.Placeables;
using SteamShelf.PlayerTools;
using TMPro;
using UnityEngine;

namespace Boxroom_MusicEX
{
    internal static class RecordWorldPatches
    {
        // The shelf and placed meshes share the same cover plane. Align to that plane in the
        // renderer's own coordinates so both shelf layouts and player placement keep working.
        private const float ShelfScale = .33f;
        private static readonly Vector3 SleeveCenter = new Vector3(-.06696f, -.0156f, .05317f);
        private static readonly Quaternion SleeveRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        private static readonly Func<List<string>, string> BuildTrackList =
            AccessTools.MethodDelegate<Func<List<string>, string>>(AccessTools.Method(typeof(AlbumBox), "BuildTrackList"));

        private static readonly Action<ShelfAlbumBox, AlbumData> refreshShelf =
            AccessTools.MethodDelegate<Action<ShelfAlbumBox, AlbumData>>(
                AccessTools.Method(typeof(ShelfAlbumBox), "HandleMetadataReady"));
        private static readonly Action<PlacedAlbumProp, AlbumData> refreshPlaced =
            AccessTools.MethodDelegate<Action<PlacedAlbumProp, AlbumData>>(
                AccessTools.Method(typeof(PlacedAlbumProp), "HandleMetadataReady"));

        internal static void RefreshAlbum(AlbumData album)
        {
            foreach (var box in UnityEngine.Object.FindObjectsByType<ShelfAlbumBox>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (box.albumInfo?.Id == album.Id)
                    refreshShelf(box, album);
            foreach (var prop in UnityEngine.Object.FindObjectsByType<PlacedAlbumProp>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (prop.AlbumData?.Id == album.Id)
                    refreshPlaced(prop, album);
        }

        private static void Sync(Component owner, Renderer nativeMesh, TMP_Text title, TMP_Text coverTitle,
            Texture fallback, AlbumData album, bool hideCover, BoxCollider placementCollider = null)
        {
            // The native library box is a compact album picker. Its dedicated slot poses
            // position the stock cases below the rim, where a thin sleeve can disappear.
            bool libraryBox = owner is ShelfAlbumBox && owner.GetComponentInParent<UnplacedAlbumsBox>() != null;
            AlbumPhysicalFormat format = AlbumFormats.Of(album);
            var view = RecordSleeveView.FindForFormat(owner, format);
            if (nativeMesh == null || libraryBox || format == AlbumPhysicalFormat.CD)
            {
                view?.Clear();
                return;
            }

            try
            {
                var row = owner is ShelfAlbumBox ? owner.GetComponentInParent<PlaceableMediaContainer>() : null;
                bool fullSizeSlot = RecordStorageRow.IsSpecializedRow(row);
                Pose display = default;
                bool recordDisplay = format == AlbumPhysicalFormat.Vinyl && RecordStorageRow.TryGetRecordDisplayPose(row, out display);
                bool cassette = format == AlbumPhysicalFormat.Cassette;
                float halfThickness = format switch
                {
                    AlbumPhysicalFormat.Cassette => CassetteAssets.CaseDepth * .5f,
                    AlbumPhysicalFormat.EightTrack => EightTrackAssets.Thickness * .5f,
                    _ => .0045f
                };
                if (view == null)
                {
                    view = owner.gameObject.AddComponent<RecordSleeveView>();
                    // CD shelves have fixed slot spacing. Freestanding records retain
                    // the full LP dimensions and rest at the existing contact surface.
                    bool placed = placementCollider != null;
                    Vector3 placedCenter = Vector3.zero;
                    Vector3 center = SleeveCenter;
                    if (placed)
                    {
                        placedCenter = placementCollider.center + Vector3.up * (halfThickness - placementCollider.size.y * .5f);
                        center = nativeMesh.transform.InverseTransformPoint(owner.transform.TransformPoint(placedCenter));
                    }
                    Transform stockModel = nativeMesh.transform;
                    Transform parent = stockModel.parent;
                    Vector3 position = parent.InverseTransformPoint(stockModel.TransformPoint(center));
                    Quaternion rotation = Quaternion.Inverse(parent.rotation) * stockModel.rotation * SleeveRotation;
                    // Keep the sleeve outside the stock mesh hierarchy. Disabling a single
                    // renderer leaves the vanilla case visible in the world's render pass.
                    if (recordDisplay)
                    {
                        position = parent.InverseTransformPoint(display.position);
                        rotation = Quaternion.Inverse(parent.rotation) * display.rotation;
                    }
                    else if (fullSizeSlot)
                    {
                        Transform root = owner.transform;
                        parent = stockModel.parent;
                        Quaternion toSlot = Quaternion.Inverse(RecordStorageRow.SlotRotation);
                        position = parent.InverseTransformPoint(root.position);
                        rotation = Quaternion.Inverse(parent.rotation) * root.rotation * toSlot * RecordStorageRow.StorageRotation(format);
                    }
                    view.Build(parent, position, rotation, placed || fullSizeSlot || recordDisplay || cassette || format == AlbumPhysicalFormat.EightTrack ? 1f : ShelfScale,
                        new[] { nativeMesh, title?.GetComponent<Renderer>(), coverTitle?.GetComponent<Renderer>() },
                        coverTitle, fallback, includeRecord: false, format);
                    view.ConfigureWorldModels(stockModel.gameObject, title?.gameObject, coverTitle?.gameObject);
                    if (placed)
                        view.ConfigurePlacedCollider(placementCollider, placedCenter);
                }
                Texture cover = hideCover && !recordDisplay ? null : MediaTextureCache.GetCoverArt(album);
                view.Show(cover, BuildTrackList(album.TrackPaths), resetSlide: false, album.DisplayName, album.Artist);
                if (fullSizeSlot && format == AlbumPhysicalFormat.Vinyl)
                    view.SetSpineTitle(album.DisplayName);
            }
            catch (Exception error)
            {
                RecordAlbumPatches.HandleFailure(view, error);
            }
        }

        [HarmonyPatch]
        private static class ShelfAlbumPatch
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ShelfAlbumBox), "HandleMetadataReady");
                yield return AccessTools.Method(typeof(ShelfAlbumBox), "HandleCoverArtReady");
            }

            private static void Postfix(ShelfAlbumBox __instance, AlbumData data, bool ___coverArtHidden, AlbumDataProvider ___provider)
            {
                Sync(__instance, __instance.rend, __instance.Text_Name, __instance.Text_NameCover,
                    __instance.nullCover, data, ___coverArtHidden);
                if (!data.CoverArtLoaded)
                {
                    var row = __instance.GetComponentInParent<PlaceableMediaContainer>();
                    if (RecordStorageRow.IsSpecializedRow(row)
                        || (AlbumFormats.Of(data) == AlbumPhysicalFormat.Vinyl && RecordStorageRow.TryGetRecordDisplayPose(row, out _)))
                        ___provider.RequestCoverArt();
                }
            }
        }

        [HarmonyPatch(typeof(PlaceableMediaContainer), nameof(PlaceableMediaContainer.RefreshCoverArtVisibility))]
        private static class RecordRowArtworkPatch
        {
            // A full-size LP sleeve is visible between adjacent records. Each slot binds
            // its artwork through its own provider, so CD occlusion refreshes are redundant.
            private static bool Prefix(PlaceableMediaContainer __instance) => !RecordStorageRow.IsSpecializedRow(__instance);
        }

        [HarmonyPatch(typeof(ShelfAlbumBox), "ResetDisplay")]
        private static class ShelfResetPatch
        {
            private static void Postfix(ShelfAlbumBox __instance)
            {
                RecordSleeveView.FindForFormat(__instance, AlbumPhysicalFormat.CD);
            }
        }

        [HarmonyPatch]
        private static class ShelfCoverVisibilityPatch
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ShelfAlbumBox), nameof(ShelfAlbumBox.HideCoverArt));
                yield return AccessTools.Method(typeof(ShelfAlbumBox), nameof(ShelfAlbumBox.ShowCoverArt));
            }

            private static void Postfix(ShelfAlbumBox __instance, bool ___coverArtHidden)
            {
                Sync(__instance, __instance.rend, __instance.Text_Name, __instance.Text_NameCover,
                    __instance.nullCover, __instance.albumInfo, ___coverArtHidden);
            }
        }

        [HarmonyPatch]
        private static class PlacedAlbumPatch
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(PlacedAlbumProp), "HandleMetadataReady");
                yield return AccessTools.Method(typeof(PlacedAlbumProp), "HandleCoverArtReady");
            }

            private static void Postfix(PlacedAlbumProp __instance, AlbumData data, Renderer ___rend,
                TMP_Text ___nameText, TMP_Text ___coverNameText, Texture2D ___nullCoverSprite)
            {
                Sync(__instance, ___rend, ___nameText, ___coverNameText, ___nullCoverSprite, data, hideCover: false,
                    __instance.GetComponent<BoxCollider>());
            }
        }

        [HarmonyPatch(typeof(ObjectPlacer), nameof(ObjectPlacer.ShowPreviewAtPosition),
            new[] { typeof(Vector3), typeof(Quaternion), typeof(bool) })]
        private static class ShelfPreviewPatch
        {
            private static void Prefix(GameObject ___preview)
            {
                ResizeGhost(___preview, RecordStoragePatches.PreviewUsesRecordRow ? 1f : ShelfScale);
            }
        }

        [HarmonyPatch(typeof(ObjectPlacer), nameof(ObjectPlacer.UpdatePlacement))]
        private static class SurfacePreviewPatch
        {
            private static void Prefix(GameObject ___preview)
            {
                ResizeGhost(___preview, 1f);
            }
        }

        private static void ResizeGhost(GameObject preview, float scale)
        {
            // Only the clone's visual changes. Native shelf validity and loose-placement
            // collision bounds still come from the slot and full-size prop, respectively.
            if (preview == null)
                return;
            var view = RecordSleeveView.FindActive(preview.transform);
            if (view != null)
                view.ResizePlacementPreview(view.Format == AlbumPhysicalFormat.Vinyl ? scale : 1f);
        }
    }
}
