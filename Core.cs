using MelonLoader;

[assembly: MelonInfo(typeof(Boxroom_MusicEX.Core), "MusicEX - Music Expansion", "2.0.0", "MidgetBrony", null)]
[assembly: MelonGame("NestedLoop", "BOXROOM")]
[assembly: HarmonyDontPatchAll]

namespace Boxroom_MusicEX
{
    /// <summary>
    /// MelonLoader entry point for MusicEX.
    ///
    /// The mod handles album discovery, optional metadata enhancement and vinyl presentation:
    /// 1. Patch BOXROOM's one-level album scan so it visits nested folders.
    /// 2. Enrich each AlbumData object with standard audio tags and artwork fallbacks.
    /// 3. Display marked albums as vinyl sleeves in BOXROOM.
    /// </summary>
    public class Core : MelonMod
    {
        /// <summary>
        /// Controls only tag-based enrichment. Recursive folder discovery remains active even
        /// when this is false, which lets playlist-style libraries use the original BOXROOM
        /// folder names and ordering.
        /// </summary>
        internal static MelonPreferences_Entry<bool> EnableMetadataEnhancement;
        internal static MelonPreferences_Entry<float> AudioDistance;

        private static bool metadataHandlerSubscribed;

        public override void OnInitializeMelon()
        {
            MelonPreferences_Category preferences = MelonPreferences.CreateCategory("Boxroom-MusicEX");
            EnableMetadataEnhancement = preferences.CreateEntry(
                "EnableMetadataEnhancement",
                false,
                "Enable album metadata enhancement",
                "Reads embedded album/artist/title/track-number/artwork tags. Disable for playlist folders containing songs from different albums.");
            AudioDistance = preferences.CreateEntry(
                "AudioDistance", 8f, "Radio and album audio distance",
                "Maximum audible distance for BOXROOM radio and album playback.");

            RegisterModsPanelSettings();

            // Apply patches once, after registering the catalogue.
            EightTrackUnlock.Register(preferences);
            AlbumFormatOverrides.Register(preferences);
            RecordStorageFurniture.Register();
            HarmonyInstance.PatchAll();

            SetMetadataHandlerSubscription(EnableMetadataEnhancement.Value);

            LoggerInstance.Msg($"Initialized. Recursive scanning: enabled; metadata enhancement: {(EnableMetadataEnhancement.Value ? "enabled" : "disabled")}.");
        }

        public override void OnDeinitializeMelon()
        {
            // Always detach static event handlers when unloading a mod. Otherwise the game can
            // retain the mod instance and call stale code after a reload.
            NativeMusicSettings.Restore();
            RecordAlbumPatches.Release();
            RecordStorageFurniture.Release();
            EightTrackUnlock.Release();
            AlbumFormatOverrides.Release();
            foreach (var picker in UnityEngine.Resources.FindObjectsOfTypeAll<InspectAlbumFormatPicker>())
                UnityEngine.Object.Destroy(picker.gameObject);
            SetMetadataHandlerSubscription(false);
        }

        public override void OnUpdate()
        {
            EightTrackUnlock.Check();
            RecordStorageFurniture.CheckCatalogue();
            NativeMusicSettings.Tick();
            RadioDistanceController.Update();
        }

        /// <summary>
        /// Updates the preference and the live event subscription, then rebuilds the album
        /// registry. Rescanning is important when switching off: it replaces already-enriched
        /// AlbumData objects with BOXROOM's original folder-based versions.
        /// </summary>
        internal static void SetMetadataEnhancement(bool enabled, bool rescanLibrary)
        {
            if (EnableMetadataEnhancement == null) return;

            EnableMetadataEnhancement.Value = enabled;
            MelonPreferences.Save();
            SetMetadataHandlerSubscription(enabled);

            if (rescanLibrary)
            {
                _ = SteamShelf.Media.Albums.AlbumLibrarySystem.ScanLibraryAsync();
            }
        }

        private static void SetMetadataHandlerSubscription(bool subscribe)
        {
            if (subscribe && !metadataHandlerSubscribed)
            {
                // BOXROOM raises this event after constructing each album. Subscribing here lets
                // us improve that same AlbumData object before most game systems display it.
                SteamShelf.Media.Albums.AlbumLibrarySystem.OnAlbumReady += AlbumMetadataEnhancer.Enrich;
                metadataHandlerSubscribed = true;
            }
            else if (!subscribe && metadataHandlerSubscribed)
            {
                SteamShelf.Media.Albums.AlbumLibrarySystem.OnAlbumReady -= AlbumMetadataEnhancer.Enrich;
                metadataHandlerSubscribed = false;
            }
        }

        private static void RegisterModsPanelSettings()
        {
            global::ModsPanel.ModSection settings = global::ModsPanel.ModsPanelApi
                .RegisterSection("MidgetBrony.Boxroom-MusicEX", "BOXROOM MusicEX", 110)
                .Clear()
                .AddLabel("musicex-heading", "MusicEX")
                .AddToggle(
                    "enable-metadata",
                    "Use embedded music metadata",
                    () => EnableMetadataEnhancement?.Value == true,
                    enabled => SetMetadataEnhancement(enabled, rescanLibrary: true))
                .AddSlider(
                    "audio-distance",
                    "Radio / album audio distance",
                    () => AudioDistance?.Value ?? 8f,
                    value => { AudioDistance.Value = UnityEngine.Mathf.Clamp(value, 1f, 25f); MelonPreferences.Save(); },
                    1f, 25f, false, "0.0 m")
                .AddLabel(
                    "metadata-warning",
                    "ON: Uses embedded album, artist, track title, track number, and artwork tags. Best when each folder is one real album.\n\nOFF: Keeps BOXROOM's folder-based album names, filename order, and folder artwork. Recommended for playlist or mix folders.");
            NativeMusicSettings.Register(settings);
        }
    }
}
