using System.IO;
using HarmonyLib;
using SteamShelf;
using SteamShelf.Audio;
using SteamShelf.ControlHints;
using SteamShelf.Media;
using SteamShelf.Media.Albums;
using SteamShelf.PlayerTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Boxroom_MusicEX
{
    internal enum AlbumPhysicalFormat { CD, Vinyl, Cassette, EightTrack }

    internal static class AlbumFormats
    {
        internal static AlbumPhysicalFormat Of(AlbumData album)
        {
            string folder = album?.FolderPath;
            AlbumPhysicalFormat detected = FromMarkers(folder);
            if (detected == AlbumPhysicalFormat.EightTrack && album.TrackPaths?.Count > 0)
                EightTrackUnlock.Discover();
            return AlbumFormatOverrides.Get(folder) ?? detected;
        }

        internal static AlbumPhysicalFormat FromFolder(string folder) =>
            AlbumFormatOverrides.Get(folder) ?? FromMarkers(folder);

        internal static AlbumPhysicalFormat FromMarkers(string folder)
        {
            if (string.IsNullOrEmpty(folder))
                return AlbumPhysicalFormat.CD;
            if (EightTrackUnlock.HasMarker(folder))
                return AlbumPhysicalFormat.EightTrack;
            if (File.Exists(Path.Combine(folder, "cassette.txt")))
                return AlbumPhysicalFormat.Cassette;
            return File.Exists(Path.Combine(folder, "record.txt")) ? AlbumPhysicalFormat.Vinyl : AlbumPhysicalFormat.CD;
        }
    }

    internal abstract class MusicExAlbumPlayer : Interactable_Radio, IInteractable
    {
        internal abstract AlbumPhysicalFormat Format { get; }
        internal bool IsPlaying => RecordPlayerPlayback.ActiveRadio() == this
            && Singleton<AudioManager>.HasInstance()
            && Singleton<AudioManager>.Instance.Music.IsPlayingAlbum;
        internal virtual void OnAlbum(AlbumData album) { }

        protected virtual void OnEnable() => RecordPlayerPlayback.Players.Add(this);
        protected virtual void OnDisable() => RecordPlayerPlayback.Players.Remove(this);

        void IInteractable.OnInteract()
        {
            if (IsPlaying)
                Singleton<AudioManager>.Instance.Music.Skip();
        }

        void IInteractable.OnAlternateInteract()
        {
            if (IsPlaying)
                RecordPlayerPlayback.Stop(this);
        }
    }

    internal sealed class MusicExRecordPlayer : MusicExAlbumPlayer
    {
        private const float LoadStart = 3.30f;
        private const float LoadEnd = 4.80f;
        private const float ArmEngage = 7.85f;
        [SerializeField] private MeshRenderer body;
        [SerializeField] private Transform tonearm;
        [SerializeField] private Transform disc;
        private float loadAmount;
        private float spin;

        internal MeshRenderer Body => body;

        internal override AlbumPhysicalFormat Format => AlbumPhysicalFormat.Vinyl;

        internal void Initialize(MeshRenderer deck, Transform arm, Transform record)
        {
            body = deck;
            tonearm = arm;
            disc = record;
            ParkDisc();
        }

        private void ParkDisc()
        {
            disc.gameObject.SetActive(false);
            Pose mounted = RecordPlayerAssets.SampleDisc(LoadEnd);
            disc.SetLocalPositionAndRotation(mounted.position, mounted.rotation);
            spin = 0f;
        }

        internal override void OnAlbum(AlbumData album)
        {
            Texture artwork = MediaTextureCache.GetCoverArt(album);
            var renderer = disc.GetComponent<MeshRenderer>();
            if (artwork == null)
            {
                renderer.SetPropertyBlock(null, 1);
                return;
            }
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_BaseMap", artwork);
            renderer.SetPropertyBlock(properties, 1);
        }

        private void LateUpdate()
        {
            bool playing = IsPlaying;
            if (!playing && loadAmount == 0f)
                return;

            float elapsed = Time.unscaledDeltaTime;
            loadAmount = Mathf.MoveTowards(loadAmount, playing ? 1f : 0f, elapsed / .95f);
            float sourceTime = Mathf.Lerp(LoadStart, LoadEnd, loadAmount);
            float armTravel = Mathf.InverseLerp(.55f, 1f, loadAmount);
            float armTime = Mathf.Lerp(Mathf.Min(sourceTime, 4.20f), ArmEngage, armTravel);
            Pose arm = RecordPlayerAssets.SampleTonearm(armTime);
            Quaternion parked = RecordPlayerAssets.SampleTonearm(0f).rotation;
            tonearm.SetLocalPositionAndRotation(arm.position,
                Quaternion.Slerp(parked, arm.rotation, Mathf.SmoothStep(0f, 1f, loadAmount * 5f)));
            Pose record = RecordPlayerAssets.SampleDisc(sourceTime);
            if (loadAmount == 1f)
                spin = Mathf.Repeat(spin + 200f * elapsed, 360f);

            disc.SetLocalPositionAndRotation(record.position, Quaternion.AngleAxis(spin, Vector3.up) * record.rotation);
            if (loadAmount == 0f)
                ParkDisc();
            else if (!disc.gameObject.activeSelf)
                disc.gameObject.SetActive(true);
        }

    }

    internal static class RecordPlayerPlayback
    {
        internal static readonly HashSet<MusicExAlbumPlayer> Players = new();

        private static readonly AccessTools.FieldRef<Interactable_Radio> activeRadio =
            AccessTools.StaticFieldRefAccess<Interactable_Radio>(AccessTools.Field(typeof(Interactable_Radio), "ACTIVE_RADIO"));
        private static readonly Action<Interactable_Radio, AlbumData> playAlbum =
            AccessTools.MethodDelegate<Action<Interactable_Radio, AlbumData>>(
                AccessTools.Method(typeof(Interactable_Radio), "PlayAlbumInternal"));
        private static readonly Action<Interactable_Radio> turnOff =
            AccessTools.MethodDelegate<Action<Interactable_Radio>>(AccessTools.Method(typeof(Interactable_Radio), "TurnOff"));
        private static readonly AccessTools.FieldRef<PlayerInteractionTool, IInteractable> lookTarget =
            AccessTools.FieldRefAccess<PlayerInteractionTool, IInteractable>("currentLookingAtInteractable");

        private static readonly AccessTools.FieldRef<Interactable_Radio, string> playingAlbumId =
            AccessTools.FieldRefAccess<Interactable_Radio, string>("playingAlbumId");

        [ThreadStatic] private static PlayerInteractionTool interactionTool;
        private const string PlayHint = "MusicEX.RecordPlayer.Play";
        private const string PlayCassetteHint = "MusicEX.RecordPlayer.PlayCassette";
        private const string StopCassetteHint = "MusicEX.RecordPlayer.StopCassette";
        private const string PlayEightTrackHint = "MusicEX.Player.PlayEightTrack";
        private const string EjectEightTrackHint = "MusicEX.Player.EjectEightTrack";
        private const string NextHint = "MusicEX.RecordPlayer.Next";
        private const string StopHint = "MusicEX.RecordPlayer.Stop";
        private static HintHandle primaryHint;
        private static HintHandle stopHint;
        private static string currentPrimaryLabel;
        private static string currentStopLabel;

        internal static Interactable_Radio ActiveRadio() => activeRadio();
        internal static void Stop(MusicExAlbumPlayer player) => turnOff(player);

        internal static void OnFormatChanged(AlbumData album, AlbumPhysicalFormat format)
        {
            if (ActiveRadio() is MusicExAlbumPlayer player && player.Format != format
                && string.Equals(playingAlbumId(player), album.Id, StringComparison.Ordinal))
                Stop(player);
        }

        internal static void Release() => UpdateHints(null, null);

        private static bool PlayAt(Interactable_Radio radio, AlbumData album)
        {
            if (radio == null || album?.TrackPaths == null || !album.TrackPaths.Any(File.Exists))
                return false;
            playAlbum(radio, album);
            return ActiveRadio() == radio && Singleton<AudioManager>.HasInstance()
                && Singleton<AudioManager>.Instance.Music.IsPlayingAlbum;
        }

        private static Interactable_Radio FindNearest(AlbumPhysicalFormat format)
        {
            Vector3 origin = Camera.main is Camera camera ? camera.transform.position : Vector3.zero;
            Interactable_Radio nearest = null;
            float distance = float.PositiveInfinity;
            IEnumerable<Interactable_Radio> candidates = format != AlbumPhysicalFormat.CD ? Players
                : Object.FindObjectsByType<Interactable_Radio>(FindObjectsSortMode.None);
            foreach (Interactable_Radio radio in candidates)
            {
                if (radio == null || !radio.isActiveAndEnabled)
                    continue;
                if (radio is MusicExAlbumPlayer player && (player.Format != format || player.SaveState == null))
                    continue;
                float candidate = (radio.transform.position - origin).sqrMagnitude;
                if (candidate >= distance)
                    continue;
                distance = candidate;
                nearest = radio;
            }
            return nearest;
        }

        private static bool CanSkipHeldTape(MusicExAlbumPlayer player, AlbumData album) =>
            player.Format is AlbumPhysicalFormat.Cassette or AlbumPhysicalFormat.EightTrack && player.IsPlaying && !string.IsNullOrEmpty(album?.Id)
            && string.Equals(playingAlbumId(player), album.Id, StringComparison.Ordinal);

        private static void UpdateHints(MusicExAlbumPlayer player, PlayerInteractionTool tool)
        {
            bool placed = player != null && player.SaveState != null;
            bool playing = placed && tool != null && !tool.IsHoldingProp && player.IsPlaying;
            string primary = playing ? NextHint : null;
            if (placed && tool != null && tool.IsHoldingAlbumBox && tool.CurrentHeldAlbumData is AlbumData album
                && AlbumFormats.Of(album) == player.Format)
            {
                primary = CanSkipHeldTape(player, album) ? NextHint : player.Format switch
                {
                    AlbumPhysicalFormat.Cassette => PlayCassetteHint,
                    AlbumPhysicalFormat.EightTrack => PlayEightTrackHint,
                    _ => PlayHint
                };
            }
            if (currentPrimaryLabel != primary)
            {
                primaryHint?.Dispose();
                primaryHint = primary == null ? null : MakeHint("Primary", primary);
                currentPrimaryLabel = primary;
            }

            string stop = !playing ? null : player.Format switch
            {
                AlbumPhysicalFormat.Cassette => StopCassetteHint,
                AlbumPhysicalFormat.EightTrack => EjectEightTrackHint,
                _ => StopHint
            };
            if (currentStopLabel != stop)
            {
                stopHint?.Dispose();
                stopHint = stop == null ? null : MakeHint("Secondary", stop);
                currentStopLabel = stop;
            }
        }

        private static HintHandle MakeHint(string binding, string label) =>
            new("MusicEX.RecordPlayer." + binding, new ControlHint
            {
                actionLabel = label,
                bindingKeys = new[] { binding },
                priority = 3
            });

        [HarmonyPatch(typeof(Loc), nameof(Loc.Get))]
        private static class HintText
        {
            private static bool Prefix(string key, ref string __result)
            {
                string label = key switch
                {
                    PlayHint => "Play Record",
                    PlayCassetteHint => "Play Cassette",
                    PlayEightTrackHint => "Play 8-Track",
                    EjectEightTrackHint => "Eject 8-Track",
                    StopCassetteHint => "Stop Cassette",
                    NextHint => "Next Track",
                    StopHint => "Stop Record",
                    _ => null
                };
                if (label == null)
                    return true;
                __result = label;
                return false;
            }
        }

        [HarmonyPatch(typeof(Interactable_Radio), nameof(Interactable_Radio.TryPlayAlbum))]
        private static class AlbumButton
        {
            private static bool Prefix(AlbumData album, ref bool __result)
            {
                Interactable_Radio current = ActiveRadio();
                AlbumPhysicalFormat format = AlbumFormats.Of(album);
                if (interactionTool != null && interactionTool.IsHoldingAlbumBox
                    && lookTarget(interactionTool) is Interactable_Radio target)
                {
                    if (target is MusicExAlbumPlayer player)
                    {
                        __result = false;
                        if (format != player.Format || player.SaveState == null)
                            return false;

                        if (CanSkipHeldTape(player, album))
                        {
                            ((IInteractable)player).OnInteract();
                            __result = true;
                        }
                        else
                        {
                            __result = PlayAt(player, album);
                        }
                        return false;
                    }
                    if (format == AlbumPhysicalFormat.EightTrack)
                    {
                        __result = false;
                        return false;
                    }
                    if (format != AlbumPhysicalFormat.CD || current is MusicExAlbumPlayer)
                    {
                        __result = PlayAt(target, album);
                        return false;
                    }
                    return true;
                }

                if (format != AlbumPhysicalFormat.CD)
                {
                    var nearest = current is MusicExAlbumPlayer active && active.Format == format
                        ? current : FindNearest(format);
                    if (nearest != null)
                    {
                        __result = PlayAt(nearest, album);
                        return false;
                    }
                }

                if (format == AlbumPhysicalFormat.EightTrack)
                {
                    __result = false;
                    return false;
                }
                if (current != null && current is not MusicExAlbumPlayer)
                    return true;
                if (current == null && Players.Count == 0)
                    return true;
                __result = PlayAt(FindNearest(AlbumPhysicalFormat.CD), album);
                return false;
            }
        }

        [HarmonyPatch(typeof(Interactable_Radio), "PlayAlbumInternal")]
        private static class PlayerAlbum
        {
            private static bool Prefix(Interactable_Radio __instance, AlbumData album) =>
                __instance is not MusicExAlbumPlayer player || AlbumFormats.Of(album) == player.Format;

            private static void Postfix(Interactable_Radio __instance, AlbumData album)
            {
                if (__instance is MusicExAlbumPlayer player && player.IsPlaying)
                    player.OnAlbum(album);
            }
        }

        [HarmonyPatch(typeof(Interactable_Radio), "TurnOn")]
        private static class DefaultStation
        {
            private static bool Prefix(Interactable_Radio __instance) => __instance is not MusicExAlbumPlayer;
        }

        [HarmonyPatch(typeof(Interactable_Radio), "StartDefaultMusic")]
        private static class FailedAlbum
        {
            private static bool Prefix(Interactable_Radio __instance)
            {
                if (__instance is not MusicExAlbumPlayer player)
                    return true;
                if (ActiveRadio() == player)
                    Stop(player);
                return false;
            }
        }

        [HarmonyPatch(typeof(Interactable_Radio), "RestoreDefaultMusic")]
        private static class FinishedAlbum
        {
            private static bool Prefix(Interactable_Radio __instance)
            {
                if (__instance is not MusicExAlbumPlayer player)
                    return true;
                Stop(player);
                return false;
            }
        }

        [HarmonyPatch(typeof(PlayerInteractionTool), nameof(PlayerInteractionTool.OnUpdate))]
        private static class Interact
        {
            private static void Prefix(PlayerInteractionTool __instance, out PlayerInteractionTool __state)
            {
                __state = interactionTool;
                interactionTool = __instance;
            }

            private static void Finalizer(PlayerInteractionTool __state) => interactionTool = __state;

            private static void Postfix(PlayerInteractionTool __instance, IInteractable ___currentLookingAtInteractable) =>
                UpdateHints(___currentLookingAtInteractable as MusicExAlbumPlayer, __instance);
        }

        [HarmonyPatch(typeof(PlayerInteractionTool), nameof(PlayerInteractionTool.OnToolDeactivated))]
        private static class ClearHints
        {
            private static void Postfix() => Release();
        }

        [HarmonyPatch(typeof(PlayerInteractionTool), "UpdateHeldPlacement")]
        private static class HeldPreview
        {
            private static bool Prefix(PlayerInteractionTool __instance, IInteractable ___currentLookingAtInteractable,
                PlayerToolController ___controller)
            {
                if (!__instance.IsHoldingAlbumBox || ___currentLookingAtInteractable is not MusicExAlbumPlayer)
                    return true;
                ___controller.ObjectPlacer.SetPaused(true);
                return false;
            }
        }
    }
}
