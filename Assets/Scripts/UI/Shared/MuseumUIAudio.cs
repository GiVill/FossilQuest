using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.UI.Shared
{
    /// <summary>
    /// Riproduce i suoni dei pannelli dal profilo condiviso tra menu e museo.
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

        // Limita il suono di passaggio quando il puntatore attraversa più pulsanti rapidamente.
        public static void PlayHover()
        {
            var p = GetProfile();
            if (!p || !p.hoverClip) return;
            float now = Time.unscaledTime;
            if (now - lastHoverAt < HoverCooldownSeconds) return;
            lastHoverAt = now;
            PlayClip(p.hoverClip, p.hoverVolume, p.hoverPitch + Random.Range(-0.03f, 0.03f));
        }

        // Sceglie una variante del click e applica un intervallo minimo tra due riproduzioni.
        public static void PlayClick()
        {
            var p = GetProfile();
            if (!p) return;
            float now = Time.unscaledTime;
            if (now - lastClickAt < ClickCooldownSeconds) return;

            // Come per gli effetti di gioco, salta le clip vuote ed evita ripetizioni consecutive.
            if (!SoundPlaybackRules.TrySelectClip(p.clickClips, lastClickIndex, count => Random.Range(0, count),
                    out var clip, out int index))
                return;

            lastClickAt = now;
            lastClickIndex = index;
            PlayClip(clip, p.clickVolume, 1f + Random.Range(-0.03f, 0.03f));
        }

        // Usa il click standard come ripiego quando il profilo non ha una clip per il toggle.
        public static void PlayToggle()
        {
            var p = GetProfile();
            if (!p) return;
            if (p.toggleClip)
                PlayClip(p.toggleClip, p.toggleVolume, 1f + Random.Range(-0.02f, 0.02f));
            else
                PlayClick();
        }

        public static void PlayPanelOpen()
        {
            var p = GetProfile();
            if (p) PlayClip(p.panelOpenClip, p.panelOpenVolume);
        }

        public static void PlayPanelClose()
        {
            var p = GetProfile();
            if (p) PlayClip(p.panelCloseClip, p.panelCloseVolume);
        }

        public static void PlayMicStart()
        {
            var p = GetProfile();
            if (p) PlayClip(p.micStartClip, p.micStartVolume);
        }

        public static void PlayMicStop()
        {
            var p = GetProfile();
            if (p) PlayClip(p.micStopClip, p.micStopVolume);
        }

        public static void PlayConfirm()
        {
            var p = GetProfile();
            if (p) PlayClip(p.confirmClip, p.confirmVolume);
        }

        public static void PlayError()
        {
            var p = GetProfile();
            if (p) PlayClip(p.errorClip, p.errorVolume);
        }

        // Cerca il profilo in Resources una sola volta per sessione.
        private static MuseumUIAudioProfile GetProfile()
        {
            if (!profileLookedUp)
            {
                profile = Resources.Load<MuseumUIAudioProfile>(ResourcePath);
                profileLookedUp = true;
            }

            return profile;
        }

        // Riproduce una clip sulla sorgente condivisa, collegata al gruppo UI del mixer.
        private static void PlayClip(AudioClip clip, float volume, float pitch = 1f)
        {
            if (!clip || volume <= 0.001f) return;

            if (!source)
            {
                // La stessa sorgente 2D accompagna anche il passaggio da una scena all'altra.
                var host = new GameObject("MuseumUIAudio (Runtime)");
                Object.DontDestroyOnLoad(host);
                source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
                source.priority = 64;
            }

            if (profile.uiMixerGroup && source.outputAudioMixerGroup != profile.uiMixerGroup)
                source.outputAudioMixerGroup = profile.uiMixerGroup;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }
    }
}
