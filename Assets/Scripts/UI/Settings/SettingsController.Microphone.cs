using System;
using System.Collections;
using System.Collections.Generic;
using FossilAR.UI.Shared;
using TMPro;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace FossilAR.UI.Settings
{
    public sealed partial class SettingsController
    {
        private const float MicTestDurationSeconds = 5f;
        private const int MicSampleRate = 16000;
        private const int MicSampleWindow = 512;
        private const float MicSignalDetectedThreshold = 0.12f;

        private readonly List<GameObject> spawnedMicOptions = new();

        private bool micDropdownOpen;
        private Coroutine micTestRoutine;
        private AudioClip micTestClip;
        private string micTestDevice;
#if UNITY_ANDROID && !UNITY_EDITOR
        private bool micPermissionPending;
#endif

        private void OnRefreshMicrophones() => RefreshMicrophones(announce: true);

        private void RefreshMicrophones(bool announce)
        {
            if (!view) return;

            string resolved = SettingsStore.ResolveMicrophone(out var devices);
            string saved = SettingsStore.SelectedMicrophone;
            bool savedConnected = !string.IsNullOrEmpty(saved) && string.Equals(saved, resolved, StringComparison.Ordinal);

            if (view.micCountLabel)
            {
                view.micCountLabel.text = devices.Length switch
                {
                    0 => "Nessun microfono rilevato",
                    1 => "1 dispositivo rilevato",
                    _ => $"{devices.Length} dispositivi rilevati"
                };
            }

            if (view.micDropdownLabel)
            {
                if (devices.Length == 0)
                    view.micDropdownLabel.text = "Nessun microfono disponibile";
                else if (savedConnected)
                    view.micDropdownLabel.text = saved;
                else
                    view.micDropdownLabel.text = "Predefinito · " + resolved;
            }

            if (view.micDropdownButton) view.micDropdownButton.interactable = devices.Length > 0;
            if (view.micTestButton) view.micTestButton.interactable = devices.Length > 0;

            RebuildMicDropdownOptions(devices, savedConnected ? saved : string.Empty);

            if (announce)
            {
                if (devices.Length == 0)
                    ShowActionFeedback("Nessun microfono rilevato sul dispositivo.", isWarning: true);
                else
                    ShowActionFeedback($"Elenco microfoni aggiornato ({devices.Length} rilevati).");
            }
        }

        private void RebuildMicDropdownOptions(string[] devices, string activeSavedName)
        {
            for (int i = 0; i < spawnedMicOptions.Count; i++)
            {
                var old = spawnedMicOptions[i];
                if (!old) continue;
                if (old.TryGetComponent<UIHoverHelp>(out var oldHover))
                    footer?.Unregister(oldHover);
                old.SetActive(false);
                Destroy(old);
            }
            spawnedMicOptions.Clear();

            if (!view || !view.micDropdownListContent || !view.micOptionTemplate || devices.Length == 0)
                return;

            // Una preferenza vuota segue il primo microfono disponibile sul sistema.
            string defaultCaption = "Predefinito · " + devices[0];
            AddMicOption(defaultCaption, string.Empty, string.IsNullOrEmpty(activeSavedName),
                "Usa automaticamente il microfono principale del visore o del sistema.");

            for (int i = 0; i < devices.Length; i++)
            {
                string device = devices[i];
                bool isSelected = !string.IsNullOrEmpty(activeSavedName) &&
                                  string.Equals(device, activeSavedName, StringComparison.Ordinal);
                AddMicOption(device, device, isSelected, $"Seleziona il microfono \"{device}\" per la guida IA.");
            }
        }

        private void AddMicOption(string caption, string storedDeviceName, bool selected, string hoverHelp)
        {
            var optionBtn = Instantiate(view.micOptionTemplate, view.micDropdownListContent);
            optionBtn.name = "MicOption_" + spawnedMicOptions.Count;
            optionBtn.gameObject.SetActive(true);
            spawnedMicOptions.Add(optionBtn.gameObject);

            if (view.theme)
                optionBtn.colors = selected ? view.theme.CreateActiveToggleColors() : view.theme.CreateSecondaryColors();

            var labels = optionBtn.GetComponentsInChildren<TMP_Text>(true);
            if (labels.Length > 0)
            {
                labels[0].text = caption;
                if (view.theme)
                    labels[0].color = selected ? view.theme.statusOkText : view.theme.inkPrimary;
                labels[0].fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
            }
            if (labels.Length > 1)
            {
                labels[1].text = selected ? "ATTIVO" : string.Empty;
                if (view.theme)
                    labels[1].color = view.theme.statusOkText;
            }

            if (optionBtn.TryGetComponent<UIHoverHelp>(out var helper))
            {
                helper.HelpText = hoverHelp;
                footer?.Register(helper);
            }

            optionBtn.onClick.RemoveAllListeners();
            optionBtn.onClick.AddListener(() => OnSelectMicrophone(storedDeviceName, caption));
        }

        private void OnToggleMicDropdown()
        {
            if (micDropdownOpen)
            {
                CloseMicDropdown();
                return;
            }

            RefreshMicrophones(announce: false);
            if (spawnedMicOptions.Count == 0)
            {
                ShowActionFeedback("Nessun microfono disponibile da selezionare.", isWarning: true);
                return;
            }

            micDropdownOpen = true;
            view?.SetMicDropdownOpen(true);
        }

        private void CloseMicDropdown()
        {
            micDropdownOpen = false;
            view?.SetMicDropdownOpen(false);
        }

        private void OnSelectMicrophone(string storedDeviceName, string displayCaption)
        {
            StopMicTest(resetUi: true);
            SettingsStore.SelectedMicrophone = storedDeviceName;
            CloseMicDropdown();
            RefreshMicrophones(announce: false);
            ShowActionFeedback($"Microfono selezionato: {displayCaption}.");
        }

        private void OnMicTestClicked()
        {
            CloseMicDropdown();
            if (micTestRoutine != null)
            {
                StopMicTest(resetUi: false);
                view?.SetMicTestVisual(false, 0f, "Test interrotto · pronto", "--");
                ShowActionFeedback("Test microfono interrotto.");
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                view?.SetMicTestVisual(false, 0f, "Consenti il microfono nel visore", "--", isError: true);
                ShowActionFeedback("Consenti l'accesso al microfono e premi di nuovo Test.", isWarning: true);
                if (micPermissionPending) return;
                micPermissionPending = true;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ =>
                {
                    micPermissionPending = false;
                    RefreshMicrophones(announce: false);
                    view?.SetMicTestVisual(false, 0f, "Permesso concesso · premi Test", "--", isOk: true);
                };
                callbacks.PermissionDenied += _ =>
                {
                    micPermissionPending = false;
                    view?.SetMicTestVisual(false, 0f, "Microfono bloccato nel visore", "--", isError: true);
                };
                callbacks.PermissionRequestDismissed += _ => { micPermissionPending = false; };
                Permission.RequestUserPermission(Permission.Microphone, callbacks);
                return;
            }
#endif

            string device = SettingsStore.ResolveMicrophone(out _);
            if (string.IsNullOrEmpty(device))
            {
                RefreshMicrophones(announce: false);
                view?.SetMicTestVisual(false, 0f, "Nessun microfono rilevato", "--", isError: true);
                ShowActionFeedback("Nessun microfono disponibile per il test.", isWarning: true);
                return;
            }

            if (Microphone.IsRecording(device))
            {
                ShowActionFeedback("Microfono già in uso. Termina la registrazione e riprova.", isWarning: true);
                return;
            }
            try
            {
                Microphone.GetDeviceCaps(device, out int minRate, out int maxRate);
                int rate = Mathf.Clamp(MicSampleRate, minRate > 0 ? minRate : MicSampleRate, maxRate > 0 ? maxRate : MicSampleRate);
                micTestClip = Microphone.Start(device, true, 6, rate);
            }
            catch (Exception)
            {
                micTestClip = null;
            }

            if (!micTestClip)
            {
                MuseumUIAudio.PlayError();
                view?.SetMicTestVisual(false, 0f, "Impossibile avviare il microfono", "--", isError: true);
                ShowActionFeedback("Errore nell'avvio del microfono selezionato.", isWarning: true);
                return;
            }

            micTestDevice = device;
            micTestRoutine = StartCoroutine(RunMicTestRoutine(device));
        }

        // Misura il livello dei campioni più recenti per aggiornare la barra del microfono.
        private IEnumerator RunMicTestRoutine(string device)
        {
            MuseumUIAudio.PlayMicStart();
            ShowActionFeedback($"Test microfono attivo su \"{device}\" (5 s)…", duration: MicTestDurationSeconds);
            view?.SetMicTestVisual(true, 0f, "In ascolto… parla ora", "0%");

            float[] buffer = new float[MicSampleWindow];
            float startedAt = Time.unscaledTime;
            float smoothedLevel = 0f;
            float peakLevel = 0f;
            bool detected = false;

            while (Time.unscaledTime - startedAt < MicTestDurationSeconds)
            {
                int pos = Microphone.GetPosition(device);
                float instant = 0f;

                if (pos >= MicSampleWindow && micTestClip)
                {
                    int startSample = pos - MicSampleWindow;
                    if (micTestClip.GetData(buffer, startSample))
                    {
                        float sumSq = 0f;
                        for (int i = 0; i < buffer.Length; i++)
                            sumSq += buffer[i] * buffer[i];
                        float rms = Mathf.Sqrt(sumSq / buffer.Length);
                        instant = Mathf.Clamp01(rms * 10f);
                    }
                }

                float dt = Time.unscaledDeltaTime;
                float speed = instant > smoothedLevel ? 22f : 9f;
                smoothedLevel = Mathf.Lerp(smoothedLevel, instant, 1f - Mathf.Exp(-speed * dt));
                peakLevel = Mathf.Max(peakLevel, smoothedLevel);
                if (smoothedLevel >= MicSignalDetectedThreshold)
                    detected = true;

                int pct = Mathf.RoundToInt(smoothedLevel * 100f);
                string status = detected ? "Segnale rilevato · microfono attivo" : "In ascolto… parla ora";
                view?.SetMicTestVisual(true, smoothedLevel, status, pct + "%", isOk: detected);
                yield return null;
            }

            CleanupMicRecording();
            micTestRoutine = null;

            if (detected)
            {
                MuseumUIAudio.PlayConfirm();
                view?.SetMicTestVisual(false, Mathf.Clamp(peakLevel, 0.35f, 0.85f),
                    "Microfono OK · voce rilevata", "OK", isOk: true);
                ShowActionFeedback("Test completato: il microfono riceve correttamente la tua voce.");
            }
            else
            {
                MuseumUIAudio.PlayError();
                view?.SetMicTestVisual(false, 0.04f,
                    "Nessun segnale rilevato · riprova", "0%", isError: true);
                ShowActionFeedback("Nessuna voce rilevata: controlla il microfono scelto o parla più vicino.", isWarning: true);
            }
        }

        private void StopMicTest(bool resetUi)
        {
            if (micTestRoutine != null)
            {
                StopCoroutine(micTestRoutine);
                micTestRoutine = null;
            }
            CleanupMicRecording();
            if (resetUi)
                view?.SetMicTestVisual(false, 0f, "Pronto · premi Test e parla", "--");
        }

        private void CleanupMicRecording()
        {
            if (!string.IsNullOrEmpty(micTestDevice))
            {
                if (Microphone.IsRecording(micTestDevice))
                    Microphone.End(micTestDevice);
                micTestDevice = null;
            }

            if (micTestClip)
            {
                Destroy(micTestClip);
                micTestClip = null;
            }
        }
    }
}
