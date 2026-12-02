using HarmonyLib;
using SteamShelf.Media;
using SteamShelf.Media.Albums;
using SteamShelf.Placeables;
using SteamShelf.PlayerTools;
using UnityEngine;

namespace Boxroom_MusicEX
{
    internal sealed class RecordStorageRow : MonoBehaviour
    {
        // The native slot positions supply the horizontal spacing. The LP stands
        // on the deck with its spine facing the front of the row.
        internal static readonly Quaternion SlotRotation = Quaternion.Euler(90, -90, 0);
        internal static readonly Quaternion SleeveRotation = Quaternion.Euler(0, -90, 0);

        private static readonly Quaternion PortraitCassette = Quaternion.Euler(0, 0, -90);

        internal static Quaternion StorageRotation(AlbumPhysicalFormat format) =>
            format == AlbumPhysicalFormat.Cassette ? SleeveRotation * PortraitCassette : SleeveRotation;

        [SerializeField] internal AlbumPhysicalFormat Format = AlbumPhysicalFormat.Vinyl;

        internal static AlbumPhysicalFormat FormatOf(PlaceableMediaContainer row) =>
            row != null && row.TryGetComponent<RecordStorageRow>(out var specialized)
                ? specialized.Format : AlbumPhysicalFormat.CD;

        internal static bool IsSpecializedRow(PlaceableMediaContainer row) =>
            FormatOf(row) != AlbumPhysicalFormat.CD;

        internal static bool TryGetRecordDisplayPose(PlaceableMediaContainer row, out Pose pose)
        {
            pose = default;
            if (row == null || row.GetComponentInParent<PlacementTag>()?.PlaceableData?.ID != "Placeable_Museum_GameStand"
                || !row.TryGetComponent<BoxCollider>(out var slot))
                return false;

            Transform frame = row.transform;
            Vector3 lip = frame.TransformPoint(slot.center - Vector3.up * (slot.size.y * .5f));
            // The Game Stand's thin slot axis points out of its tilted front face.
            pose = new Pose(lip + frame.up * (RecordSleeveView.SleeveSize * .5f),
                Quaternion.LookRotation(-frame.right, frame.up));
            return true;
        }

    }

    internal static class RecordStoragePatches
    {
        private static readonly Quaternion PlacedSleeveRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        internal static bool PreviewUsesRecordRow { get; private set; }

        [HarmonyPatch(typeof(PlaceableMediaContainer), nameof(PlaceableMediaContainer.CanAccept), new[] { typeof(IMediaItem) })]
        private static class AcceptPatch
        {
            private static void Postfix(PlaceableMediaContainer __instance, IMediaItem item, ref bool __result)
            {
                AlbumPhysicalFormat format = RecordStorageRow.FormatOf(__instance);
                if (__result && format != AlbumPhysicalFormat.CD)
                    __result = item is AlbumData album && AlbumFormats.Of(album) == format;
            }
        }

        [HarmonyPatch]
        private static class RestorePatch
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(PlaceableMediaContainer), nameof(PlaceableMediaContainer.PreRegisterPendingSlot));
                yield return AccessTools.Method(typeof(PlaceableMediaContainer), nameof(PlaceableMediaContainer.PlaceItem),
                    new[] { typeof(MediaRef), typeof(int), typeof(MediaPlacement), typeof(int) });
            }

            private static bool Prefix(PlaceableMediaContainer __instance, MediaRef mediaRef)
            {
                AlbumPhysicalFormat format = RecordStorageRow.FormatOf(__instance);
                if (format == AlbumPhysicalFormat.CD)
                    return true;

                // Album IDs are normalized absolute paths. Resolve the marker even
                // if the library registry has not finished scanning at room load.
                return mediaRef.Type == eMediaType.CDAlbum && AlbumFormats.FromFolder(mediaRef.Id) == format;
            }
        }

        [HarmonyPatch(typeof(PlayerInteractionTool), "UpdateHeldPlacement")]
        private static class RecordPreviewContextPatch
        {
            private static void Prefix(PlayerInteractionTool __instance, PlaceableMediaContainer ___currentLookingAtContainer,
                out bool __state)
            {
                __state = PreviewUsesRecordRow;
                PreviewUsesRecordRow = RecordStorageRow.IsSpecializedRow(___currentLookingAtContainer)
                    || (RecordStorageRow.TryGetRecordDisplayPose(___currentLookingAtContainer, out _)
                        && AlbumFormats.Of(__instance.CurrentHeldAlbumData) == AlbumPhysicalFormat.Vinyl);
            }

            private static void Finalizer(bool __state) => PreviewUsesRecordRow = __state;
        }

        [HarmonyPatch(typeof(PlayerInteractionTool), "GetShelfPreviewAlign")]
        private static class RecordPreviewPosePatch
        {
            private static void Postfix(PlayerInteractionTool __instance, MediaPlacement placement,
                PlaceableMediaContainer ___currentLookingAtContainer, PlacedAlbumProp ___currentHeldAlbumProp,
                float ___albumPreviewLocalUp, ref Vector3 offset, ref Vector3 euler)
            {
                if (___currentHeldAlbumProp == null || !___currentHeldAlbumProp.TryGetComponent<BoxCollider>(out var collider))
                    return;

                Vector3 nativePreviewOffset = Vector3.forward * ___albumPreviewLocalUp;
                var album = __instance.CurrentHeldAlbumData;
                if (RecordStorageRow.TryGetRecordDisplayPose(___currentLookingAtContainer, out Pose display)
                    && AlbumFormats.Of(album) == AlbumPhysicalFormat.Vinyl)
                {
                    var (position, slotRotation) = ___currentLookingAtContainer.GetSlotWorldTransform(0, album, placement, 0);
                    Quaternion relative = Quaternion.Inverse(slotRotation);
                    Quaternion aligned = relative * display.rotation * Quaternion.Inverse(PlacedSleeveRotation);
                    offset = relative * (display.position - position) - aligned * (collider.center + nativePreviewOffset);
                    euler = aligned.eulerAngles;
                    return;
                }
                if (!RecordStorageRow.IsSpecializedRow(___currentLookingAtContainer))
                    return;

                Quaternion toSlot = Quaternion.Inverse(RecordStorageRow.SlotRotation);
                Quaternion rotation = toSlot * RecordStorageRow.StorageRotation(RecordStorageRow.FormatOf(___currentLookingAtContainer))
                    * Quaternion.Inverse(PlacedSleeveRotation);
                offset = -(rotation * (collider.center + nativePreviewOffset));
                euler = rotation.eulerAngles;
            }
        }
    }
}
