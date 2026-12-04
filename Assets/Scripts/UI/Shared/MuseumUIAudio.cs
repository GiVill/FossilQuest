using UnityEngine;

namespace FossilAR.UI
{
    /// <summary>
    /// Lightweight runtime UI sound player routed to the UI AudioMixerGroup.
    /// Automatically loads Resources/MuseumUIAudioProfile and works across all scenes without scene wiring.
    /// </summary>
    public static class MuseumUIAudio
    {
        private const string ResourcePath = "MuseumUIAudioProfile";
        private const float HoverCooldownSeconds = 0.045f;
        private const float ClickCooldownSeconds = 0.035f;

        private static MuseumUIAudioProfile profile;
        private static bool profileLookedUp;
        private static AudioSource source;
        private static float lastHoverAt = float.NegativeInfinity;
        private static float lastClickAt = float.NegativeInfinity;
        private static int lastClickIndex = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            profile = null;
            profileLookedUp = false;
            source = null;
            lastHoverAt = float.NegativeInfinity;
            lastClickAt = float.NegativeInfinity;
            lastClickIndex = -1;
        }

        public static void PlayHover()
        {
            if (!TryPrepare(out var p)) return;
            if (!p.hoverClip) return;
            float now = Time.unscaledTime;
            if (now - lastHoverAt < HoverCooldownSeconds) return;
            lastHoverAt = now;
            PlayClip(p.hoverClip, p.hoverVolume, p.hoverPitch + Random.Range(-0.03f, 0.03f));
        }

        public static void PlayClick()
        {
            if (!TryPrepare(out var p)) return;
            var clips = p.clickClips;
            if (clips == null || clips.Length == 0) return;
            float now = Time.unscaledTime;
            if (now - lastClickAt < ClickCooldownSeconds) return;
            lastClickAt = now;

            int index = clips.Length == 1 ? 0 : Random.Range(0, clips.Length);
            if (clips.Length > 1 && index == lastClickIndex)
                index = (index + 1) % clips.Length;
            lastClickIndex = index;

            if (clips[index])
                PlayClip(clips[index], p.clickVolume, 1f + Random.Range(-0.03f, 0.03f));
        }

        public static void PlayToggle()
        {
            if (!TryPrepare(out var p)) return;
            if (p.toggleClip)
                PlayClip(p.toggleClip, p.toggleVolume, 1f + Random.Range(-0.02f, 0.02f));
            else
                PlayClick();
        }

        public static void PlayPanelOpen()
        {
            if (!TryPrepare(out var p)) return;
            if (p.panelOpenClip)
                PlayClip(p.panelOpenClip, p.panelOpenVolume, 1f);
        }

        public static void PlayPanelClose()
        {
            if (!TryPrepare(out var p)) return;
            if (p.panelCloseClip)
                PlayClip(p.panelCloseClip, p.panelCloseVolume, 1f);
        }

        public static void PlayMicStart()
        {
            if (!TryPrepare(out var p)) return;
            if (p.micStartClip)
                PlayClip(p.micStartClip, p.micStartVolume, 1f);
        }

        public static void PlayMicStop()
        {
            if (!TryPrepare(out var p)) return;
            if (p.micStopClip)
                PlayClip(p.micStopClip, p.micStopVolume, 1f);
        }

        public static void PlayConfirm()
        {
            if (!TryPrepare(out var p)) return;
            if (p.confirmClip)
                PlayClip(p.confirmClip, p.confirmVolume, 1f);
        }

        public static void PlayError()
        {
            if (!TryPrepare(out var p)) return;
            if (p.errorClip)
                PlayClip(p.errorClip, p.errorVolume, 1f);
        }

        private static bool TryPrepare(out MuseumUIAudioProfile resolved)
        {
            if (!profileLookedUp)
            {
                profile = Resources.Load<MuseumUIAudioProfile>(ResourcePath);
                profileLookedUp = true;
            }

            resolved = profile;
            if (!resolved) return false;

            if (!source)
            {
                var host = new GameObject("MuseumUIAudio (Runtime)");
                Object.DontDestroyOnLoad(host);
                source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
                source.priority = 64;
            }

            if (resolved.uiMixerGroup && source.outputAudioMixerGroup != resolved.uiMixerGroup)
                source.outputAudioMixerGroup = resolved.uiMixerGroup;

            return true;
        }

        private static void PlayClip(AudioClip clip, float volume, float pitch)
        {
            if (!source || !clip || volume <= 0.001f) return;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }
    }
}
