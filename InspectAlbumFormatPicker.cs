using System.IO;
using HarmonyLib;
using MelonLoader;
using Newtonsoft.Json;
using SteamShelf.Media;
using SteamShelf.Media.Albums;
using SteamShelf.Placeables;
using SteamShelf.UI;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    internal static class AlbumFormatOverrides
    {
        private static readonly Dictionary<string, AlbumPhysicalFormat> formats =
            new(Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        private static MelonPreferences_Entry<string> setting;

        internal static void Register(MelonPreferences_Category preferences)
        {
            formats.Clear();
            setting = preferences.CreateEntry("AlbumCaseFormats", "", is_hidden: true, dont_save_default: true);
            if (string.IsNullOrEmpty(setting.Value))
                return;

            try
            {
                var saved = JsonConvert.DeserializeObject<Dictionary<string, AlbumPhysicalFormat>>(setting.Value);
                if (saved == null)
                    return;
                foreach (var pair in saved)
                    if (!string.IsNullOrEmpty(pair.Key) && Enum.IsDefined(typeof(AlbumPhysicalFormat), pair.Value))
                        formats[pair.Key] = pair.Value;
            }
            catch (JsonException error)
            {
                MelonLogger.Warning($"MusicEX could not read saved case formats: {error.Message}");
            }
        }

        internal static AlbumPhysicalFormat? Get(string folder) =>
            formats.Count > 0 && !string.IsNullOrEmpty(folder)
                && formats.TryGetValue(AlbumLibrarySystem.NormalizePath(folder), out AlbumPhysicalFormat format)
                && (format != AlbumPhysicalFormat.EightTrack || EightTrackUnlock.IsUnlocked) ? format : null;

        internal static void Set(string folder, AlbumPhysicalFormat? format)
        {
            string key = AlbumLibrarySystem.NormalizePath(folder);
            if (format.HasValue)
                formats[key] = format.Value;
            else
                formats.Remove(key);
            setting.Value = formats.Count == 0 ? "" : JsonConvert.SerializeObject(formats);
            MelonPreferences.Save();
        }

        internal static void Release()
        {
            setting = null;
            formats.Clear();
        }
    }

    internal sealed class InspectAlbumFormatPicker : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Menu_Inspect, RectTransform> optionsPanel =
            AccessTools.FieldRefAccess<Menu_Inspect, RectTransform>("optionsPanel");
        private static readonly AccessTools.FieldRef<Menu_Inspect, BoxInspector> boxInspector =
            AccessTools.FieldRefAccess<Menu_Inspect, BoxInspector>("m_boxInspector");
        private static readonly AccessTools.FieldRef<PlaceableMediaContainer, MediaOccupancyGrid> occupancy =
            AccessTools.FieldRefAccess<PlaceableMediaContainer, MediaOccupancyGrid>("occupancy");
        private static readonly Action<Menu_Inspect> restorePanels = AccessTools.MethodDelegate<Action<Menu_Inspect>>(
            AccessTools.Method(typeof(Menu_Inspect), "RestoreInspectPanels"));
        private static readonly Action<Menu_Inspect> bindAnchors = AccessTools.MethodDelegate<Action<Menu_Inspect>>(
            AccessTools.Method(typeof(Menu_Inspect), "BindButtonAnchors"));
        private static readonly AlbumPhysicalFormat?[] choices =
        {
            null, AlbumPhysicalFormat.CD, AlbumPhysicalFormat.Vinyl, AlbumPhysicalFormat.Cassette, AlbumPhysicalFormat.EightTrack
        };

        private Menu_Inspect menu;
        private RectTransform panel;
        private Vector2 originalPanelSize;
        private float albumPanelHeight;
        private TMP_Dropdown dropdown;
        private TextMeshProUGUI status;

        private static InspectAlbumFormatPicker Get(Menu_Inspect menu) =>
            optionsPanel(menu) != null ? optionsPanel(menu).GetComponentInChildren<InspectAlbumFormatPicker>(true) : null;

        private static InspectAlbumFormatPicker Create(Menu_Inspect menu, RectTransform panel)
        {
            TMP_Dropdown template = Resources.FindObjectsOfTypeAll<TMP_Dropdown>()
                .FirstOrDefault(candidate => candidate.gameObject.scene == panel.gameObject.scene
                    && candidate.template != null && candidate.name == "Dropdown");
            if (template == null)
                return null;

            var root = new GameObject("MusicEX Case Format", typeof(RectTransform));
            root.SetActive(false);
            var rect = (RectTransform)root.transform;
            rect.SetParent(panel, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var picker = root.AddComponent<InspectAlbumFormatPicker>();
            picker.menu = menu;
            picker.panel = panel;
            picker.originalPanelSize = panel.sizeDelta;
            picker.dropdown = Object.Instantiate(template, rect, false);
            picker.dropdown.name = "Case Format Dropdown";
            picker.dropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
            picker.dropdown.onValueChanged.AddListener(picker.Change);
            picker.dropdown.interactable = true;
            picker.dropdown.gameObject.SetActive(true);
            var artButton = panel.Find("ChangeArt") as RectTransform;
            float left = artButton != null ? artButton.anchoredPosition.x : 26f;
            float width = artButton != null ? artButton.rect.width : 280f;
            float y = artButton != null ? artButton.anchoredPosition.y + artButton.rect.height + 16f : 288f;
            Position((RectTransform)picker.dropdown.transform, new Vector2(left, y), new Vector2(width, 52f));
            Fit(picker.dropdown.captionText);
            Fit(picker.dropdown.itemText);
            TMP_FontAsset font = picker.dropdown.captionText.font;
            MakeText(rect, "Case format", new Vector2(left, y + 61f), new Vector2(width, 34f), font, 28f);
            picker.status = MakeText(rect, "", new Vector2(left, 15f), new Vector2(width, 55f), font, 21f);
            picker.albumPanelHeight = y + 122f;
            return picker;
        }

        private static void Fit(TMP_Text label)
        {
            label.enableAutoSizing = true;
            label.fontSizeMax = 29;
            label.fontSizeMin = 18;
        }

        private static TextMeshProUGUI MakeText(RectTransform parent, string value, Vector2 position, Vector2 size,
            TMP_FontAsset font, float fontSize)
        {
            var child = new GameObject(value.Length > 0 ? value : "Format status", typeof(RectTransform));
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent, false);
            Position(rect, position, size);
            var text = child.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.text = value;
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = new Color32(241, 240, 233, 255);
            text.raycastTarget = false;
            return text;
        }

        private static void Position(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;
        }

        private static string Label(AlbumPhysicalFormat format) => format switch
        {
            AlbumPhysicalFormat.Vinyl => "Record",
            AlbumPhysicalFormat.Cassette => "Cassette",
            AlbumPhysicalFormat.EightTrack => "8-Track",
            _ => "CD"
        };

        private void Refresh(AlbumData album)
        {
            dropdown.Hide();
            bool show = album != null && !string.IsNullOrEmpty(album.FolderPath);
            panel.sizeDelta = show ? new Vector2(originalPanelSize.x, albumPanelHeight) : originalPanelSize;
            gameObject.SetActive(show);
            if (!gameObject.activeSelf)
                return;

            AlbumPhysicalFormat automatic = AlbumFormats.FromMarkers(album.FolderPath);
            var labels = new List<string>
            {
                automatic == AlbumPhysicalFormat.EightTrack && !EightTrackUnlock.IsUnlocked
                    ? "Automatic" : $"Automatic ({Label(automatic)})",
                Label(AlbumPhysicalFormat.CD), Label(AlbumPhysicalFormat.Vinyl), Label(AlbumPhysicalFormat.Cassette)
            };
            if (EightTrackUnlock.IsUnlocked)
                labels.Add(Label(AlbumPhysicalFormat.EightTrack));
            dropdown.ClearOptions();
            dropdown.AddOptions(labels);
            dropdown.SetValueWithoutNotify(Array.IndexOf(choices, AlbumFormatOverrides.Get(album.FolderPath)));
            status.text = "";
        }

        private void OnDestroy()
        {
            if (panel != null)
                panel.sizeDelta = originalPanelSize;
        }

        private void Change(int index)
        {
            var inspector = boxInspector(menu);
            AlbumData album = inspector?.HeldAlbum;
            if (album == null || string.IsNullOrEmpty(album.FolderPath) || index < 0 || index >= dropdown.options.Count)
                return;

            AlbumPhysicalFormat before = AlbumFormats.Of(album);
            AlbumPhysicalFormat? choice = choices[index];
            AlbumPhysicalFormat after = choice ?? AlbumFormats.FromMarkers(album.FolderPath);
            if (before != after && IsStoredInIncompatibleRow(album, after))
            {
                Refresh(album);
                status.text = "Pick up this album to change its format.";
                return;
            }

            // Close using the old format before swapping the meshes and button anchors.
            if (before != after && inspector.IsBoxOpen)
                inspector.CloseBox();
            AlbumFormatOverrides.Set(album.FolderPath, choice);
            if (before == after)
                return;

            RecordAlbumPatches.RefreshInspectedAlbum(inspector, album);
            RecordWorldPatches.RefreshAlbum(album);
            RecordPlayerPlayback.OnFormatChanged(album, after);
            restorePanels(menu);
            bindAnchors(menu);
            status.text = "";
        }

        private static bool IsStoredInIncompatibleRow(AlbumData album, AlbumPhysicalFormat newFormat)
        {
            foreach (var row in Object.FindObjectsByType<PlaceableMediaContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                AlbumPhysicalFormat required = RecordStorageRow.FormatOf(row);
                if (required != AlbumPhysicalFormat.CD && required != newFormat
                    && occupancy(row)?.Occupants.Any(slot => slot.Ref.Type == eMediaType.CDAlbum && slot.Ref.Id == album.Id) == true)
                    return true;
            }
            return false;
        }

        [HarmonyPatch(typeof(Menu_Inspect), "OnPreShow")]
        private static class ShowPatch
        {
            private static void Postfix(Menu_Inspect __instance)
            {
                AlbumData album = boxInspector(__instance)?.HeldAlbum;
                var picker = Get(__instance);
                if (picker == null && album != null && optionsPanel(__instance) is RectTransform panel)
                    picker = Create(__instance, panel);
                picker?.Refresh(album);
            }
        }

        [HarmonyPatch(typeof(Menu_Inspect), "SetOptionsOpen")]
        private static class OptionsPatch
        {
            private static void Postfix(Menu_Inspect __instance, bool open)
            {
                var picker = Get(__instance);
                if (picker == null)
                    return;
                if (open)
                {
                    picker.Refresh(boxInspector(__instance)?.HeldAlbum);
                    if (picker.isActiveAndEnabled)
                        picker.dropdown.Select();
                }
                else
                    picker.dropdown.Hide();
            }
        }

        [HarmonyPatch(typeof(Menu_Inspect), "TryConsumeBack")]
        private static class BackPatch
        {
            private static bool Prefix(Menu_Inspect __instance, ref bool __result)
            {
                var picker = Get(__instance);
                if (picker == null || !picker.dropdown.IsExpanded)
                    return true;
                picker.dropdown.Hide();
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(Menu_Inspect), "OnPreHide")]
        private static class HidePatch
        {
            private static void Postfix(Menu_Inspect __instance) => Get(__instance)?.dropdown.Hide();
        }
    }
}
