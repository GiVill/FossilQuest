using System;
using System.Collections.Generic;
using FossilAR.Analysis;
using FossilAR.UI.Settings;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.UIElements;

namespace FossilAR.UI.Analysis
{
    /// <summary>Collega gli elementi UXML agli aggiornamenti della chat e ai comandi del pannello.</summary>
    internal sealed class AnalysisPanelView
    {
        const string SpecimenHeaderTitle = "Reperto trovato";

        readonly UIDocument document;
        readonly VisualElement root, stage, handle, messages, requestStatus;
        readonly VisualElement specimenBadge, voiceCta, voiceKeyBadge;
        readonly Image specimen;
        readonly Label title, status, voiceMainLabel, voiceSubLabel;
        readonly ScrollView conversation;
        readonly Button retry, close, recenter, reset;
        readonly List<(Button button, Action action)> bindings = new();
        readonly List<(int exchangeIndex, Button button, Label label, Action clicked)> audioButtons = new();
        FossilDialogueHistory dialogue;
        Action<int> toggleMessageAudio;
        Action<Vector2> rotate;
        Action beginVoice, endVoice;
        IVisualElementScheduledItem waitingClock;
        bool busy, transferring, voiceBusy;
        int activeAudioExchange = -1;
        bool activeAudioLoading, activeAudioPlaying;
        VoicePhase voicePhase;
        string requestError, voiceStatus;
        float waitingSince;
        int dragPointer = int.MinValue;
        int voicePointer = int.MinValue;
        Vector2 lastPoint;

        private AnalysisPanelView(UIDocument document, VisualElement root)
        {
            this.document = document;
            this.root = root;
            stage = root.Q("specimen-stage");
            handle = root.Q("panel-handle");
            specimen = root.Q<Image>("specimen-image");
            title = root.Q<Label>("specimen-title");
            specimenBadge = root.Q("specimen-badge");
            messages = root.Q("messages");
            requestStatus = root.Q("request-status");
            status = root.Q<Label>("thinking-status");
            conversation = root.Q<ScrollView>("conversation");
            retry = root.Q<Button>("retry");
            close = root.Q<Button>("close-result");
            recenter = root.Q<Button>("recenter");
            reset = root.Q<Button>("reset-model");
            voiceCta = root.Q("voice-cta");
            voiceMainLabel = root.Q<Label>("voice-main-label");
            voiceSubLabel = root.Q<Label>("voice-sub-label");
            voiceKeyBadge = root.Q("voice-key-badge");
        }

        public static bool TryCreate(UIDocument document, out AnalysisPanelView view)
        {
            view = null;
            var root = document.rootVisualElement;
            if (!document.isActiveAndEnabled || !document.panelSettings || !document.visualTreeAsset ||
                root?.Q("museum-shell") == null)
                return false;

            var candidate = new AnalysisPanelView(document, root);
            if (candidate.stage == null || candidate.handle == null || candidate.specimen == null || candidate.title == null ||
                candidate.messages == null || candidate.requestStatus == null || candidate.status == null ||
                candidate.conversation == null || candidate.retry == null || candidate.close == null ||
                candidate.recenter == null || candidate.reset == null || candidate.voiceCta == null ||
                candidate.voiceMainLabel == null || candidate.voiceSubLabel == null || candidate.voiceKeyBadge == null)
                return false;

            view = candidate;
            return true;
        }

        public void Bind(Action closePanel, Action recenterPanel, Action retryIntroduction,
            Action<Vector2> rotateModel, Action resetModel)
        {
            Unbind();
            rotate = rotateModel;
            BindButton(close, closePanel);
            BindButton(recenter, () => { MuseumUIAudio.PlayClick(); recenterPanel?.Invoke(); });
            BindButton(reset, () => { MuseumUIAudio.PlayClick(); resetModel?.Invoke(); });
            BindButton(retry, () =>
            {
                if (!CanRetryIntroduction() || retryIntroduction == null) return;
                MuseumUIAudio.PlayClick();
                retryIntroduction();
            });
            RegisterHoverAudio(close);
            RegisterHoverAudio(recenter);
            RegisterHoverAudio(reset);
            RegisterHoverAudio(retry);
            RegisterHoverAudio(voiceCta);
            stage.RegisterCallback<PointerDownEvent>(OnPointerDown);
            stage.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            stage.RegisterCallback<PointerUpEvent>(OnPointerUp);
            stage.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            stage.RegisterCallback<PointerCaptureOutEvent>(OnCaptureOut);
            voiceCta.RegisterCallback<PointerDownEvent>(OnVoicePointerDown);
            voiceCta.RegisterCallback<PointerUpEvent>(OnVoicePointerUp);
            voiceCta.RegisterCallback<PointerCancelEvent>(OnVoicePointerCancel);
            voiceCta.RegisterCallback<PointerCaptureOutEvent>(OnVoiceCaptureOut);
        }

        public void BindVoice(Action startVoice, Action stopVoice)
        {
            beginVoice = startVoice;
            endVoice = stopVoice;
        }

        public void BindMessageAudio(Action<int> toggleAudio)
        {
            toggleMessageAudio = toggleAudio;
        }

        void BindButton(Button button, Action action)
        {
            button.clicked += action;
            bindings.Add((button, action));
        }

        public void Unbind()
        {
            foreach (var (button, action) in bindings)
                button.clicked -= action;
            bindings.Clear();
            UnregisterHoverAudio(close);
            UnregisterHoverAudio(recenter);
            UnregisterHoverAudio(reset);
            UnregisterHoverAudio(retry);
            UnregisterHoverAudio(voiceCta);
            stage.UnregisterCallback<PointerDownEvent>(OnPointerDown);
            stage.UnregisterCallback<PointerMoveEvent>(OnPointerMove);
            stage.UnregisterCallback<PointerUpEvent>(OnPointerUp);
            stage.UnregisterCallback<PointerCancelEvent>(OnPointerCancel);
            stage.UnregisterCallback<PointerCaptureOutEvent>(OnCaptureOut);
            voiceCta.UnregisterCallback<PointerDownEvent>(OnVoicePointerDown);
            voiceCta.UnregisterCallback<PointerUpEvent>(OnVoicePointerUp);
            voiceCta.UnregisterCallback<PointerCancelEvent>(OnVoicePointerCancel);
            voiceCta.UnregisterCallback<PointerCaptureOutEvent>(OnVoiceCaptureOut);
            StopWaiting();
            ResetPointers();
            ClearAudioButtons();
            toggleMessageAudio = null;
            rotate = null;
            beginVoice = null;
            endVoice = null;
        }

        public void SetVisible(bool visible)
        {
            root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible) return;
            specimen.image = null;
            StopWaiting();
            ResetPointers();
        }

        public void ShowResult(Texture image, string description)
        {
            specimen.image = image;
            specimen.scaleMode = ScaleMode.ScaleToFit;
            // Il titolo generico lascia al quiz il compito di far riconoscere il reperto.
            title.text = SpecimenHeaderTitle;
            dialogue = null;
            requestError = null;
            voicePhase = VoicePhase.Notice;
            voiceStatus = null;
            voiceBusy = false;
            activeAudioExchange = -1;
            activeAudioLoading = false;
            activeAudioPlaying = false;
            StopWaiting();
            ClearAudioButtons();
            messages.Clear();
            AddMessage(description, false);
            conversation.scrollOffset = Vector2.zero;
            RefreshControls();
        }

        public void ShowDialogue(FossilDialogueHistory session)
        {
            if (session == null) return;
            dialogue = session;
            requestError = null;
            StopWaiting();
            ClearAudioButtons();
            messages.Clear();
            VisualElement latest = null;
            for (int i = 0; i < session.Exchanges.Count; i++)
            {
                var exchange = session.Exchanges[i];
                // La prima domanda è l'istruzione interna usata per l'introduzione.
                if (i > 0) AddMessage(exchange.Question, true);
                latest = AddMessage(exchange.Answer, false, exchangeIndex: i);
            }
            if (!session.HasIntroduction)
                latest = AddMessage("Il reperto è pronto per l'analisi.", false);
            RefreshControls();
            ScrollTo(latest);
        }

        public void ShowPendingUserQuestion(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            ScrollTo(AddMessage(text, user: true));
        }

        // Il timer aggiorna l'etichetta soltanto durante l'attesa della risposta iniziale.
        public void SetWaiting()
        {
            if (!busy) waitingSince = Time.unscaledTime;
            busy = true;
            requestError = null;
            waitingClock?.Pause();
            waitingClock = root.schedule.Execute(UpdateWaitingText).Every(250);
            RefreshControls();
        }

        void UpdateWaitingText()
        {
            if (!busy) return;
            RefreshControls();
        }

        void StopWaiting()
        {
            waitingClock?.Pause();
            waitingClock = null;
            busy = false;
        }

        public void ReceiveError(string error)
        {
            StopWaiting();
            requestError = error;
            MuseumUIAudio.PlayError();
            RefreshControls();
        }

        public void SetTransferAnimationActive(bool value)
        {
            transferring = value;
            specimen.style.visibility = value ? Visibility.Hidden : Visibility.Visible;
            if (value) ResetPointers();
            RefreshControls();
        }

        public void SetVoiceStatus(VoicePhase phase, string message, bool blocksQuestions)
        {
            voicePhase = phase;
            voiceStatus = message;
            voiceBusy = blocksQuestions;
            RefreshControls();
        }

        public void SetMessageAudioState(int exchangeIndex, bool isLoading, bool isPlaying)
        {
            activeAudioExchange = exchangeIndex;
            activeAudioLoading = isLoading;
            activeAudioPlaying = isPlaying;
            RefreshAudioButtons();
        }

        bool CanStartVoice() => !busy && !voiceBusy && !transferring && dialogue?.HasIntroduction == true;
        bool CanRetryIntroduction() => !busy && !voiceBusy && !transferring &&
            !string.IsNullOrEmpty(requestError) && dialogue?.HasIntroduction == false;

        void RefreshControls()
        {
            bool analysed = dialogue?.HasIntroduction == true;
            specimenBadge?.EnableInClassList("hidden", !analysed);
            reset.SetEnabled(!transferring);

            bool failed = !string.IsNullOrEmpty(requestError);
            bool hasVoiceStatus = !string.IsNullOrEmpty(voiceStatus);
            bool isListening = voicePhase is VoicePhase.Listening or VoicePhase.RecordingLimit;
            bool isSpeaking = voicePhase == VoicePhase.Speaking;
            bool isThinking = !isListening && (busy || transferring || voicePhase == VoicePhase.Processing);
            bool ready = !isListening && !isThinking && analysed;

            voiceCta.EnableInClassList("listening", isListening);
            voiceCta.EnableInClassList("thinking", isThinking);
            voiceCta.EnableInClassList("speaking", isSpeaking);
            voiceCta.EnableInClassList("disabled", !isListening && !isSpeaking && !ready);

            if (isListening)
            {
                voiceMainLabel.text = "Ti sto ascoltando…";
                voiceSubLabel.text = voicePhase == VoicePhase.RecordingLimit
                    ? "Limite di 20 s raggiunto · rilascia per inviare"
                    : "Parla ora · rilascia A o il pulsante per inviare";
                voiceKeyBadge.EnableInClassList("hidden", true);
            }
            else if (isThinking)
            {
                if (transferring)
                {
                    voiceMainLabel.text = "Preparo il reperto…";
                    voiceSubLabel.text = "Posizionamento nella vetrina di analisi";
                }
                else if (busy)
                {
                    int seconds = Mathf.Max(0, Mathf.FloorToInt(Time.unscaledTime - waitingSince));
                    voiceMainLabel.text = "Analizzo il reperto…";
                    voiceSubLabel.text = "Attendo la guida IA · " + seconds + " s";
                }
                else
                {
                    voiceMainLabel.text = voiceStatus;
                    voiceSubLabel.text = "Un istante, la risposta apparirà nella chat";
                }
                voiceKeyBadge.EnableInClassList("hidden", true);
            }
            else if (isSpeaking)
            {
                voiceMainLabel.text = "La guida sta parlando…";
                voiceSubLabel.text = "Tieni premuto A o questo pulsante per un'altra domanda";
                voiceKeyBadge.EnableInClassList("hidden", false);
            }
            else if (ready)
            {
                voiceMainLabel.text = "Fai una domanda alla guida";
                voiceSubLabel.text = "Tieni premuto A o questo pulsante per parlare";
                voiceKeyBadge.EnableInClassList("hidden", false);
            }
            else
            {
                voiceMainLabel.text = "Domande vocali in attesa";
                voiceSubLabel.text = failed
                    ? "Usa Riprova per completare l'analisi iniziale"
                    : "Disponibile al termine dell'analisi iniziale";
                voiceKeyBadge.EnableInClassList("hidden", true);
            }

            // La fascia sotto la chat ospita gli errori con il tasto Riprova e gli avvisi vocali.
            bool showNotice = !failed && hasVoiceStatus && !isListening && !isThinking && !isSpeaking;
            requestStatus.EnableInClassList("error", failed);
            requestStatus.EnableInClassList("hidden", !failed && !showNotice);
            retry.EnableInClassList("hidden", !failed || dialogue?.HasIntroduction != false);
            retry.SetEnabled(CanRetryIntroduction());
            if (failed) status.text = requestError;
            else if (showNotice) status.text = voiceStatus;
            RefreshAudioButtons();
        }

        void RefreshAudioButtons()
        {
            bool voiceEnabled = SettingsStore.VoiceSpeechEnabled;
            bool blocked = busy || voiceBusy || transferring;
            for (int i = 0; i < audioButtons.Count; i++)
            {
                var (exchangeIndex, button, label, _) = audioButtons[i];
                bool isLoading = voiceEnabled && activeAudioLoading && activeAudioExchange == exchangeIndex;
                bool isPlaying = voiceEnabled && activeAudioPlaying && activeAudioExchange == exchangeIndex;
                button.EnableInClassList("voice-off", !voiceEnabled);
                button.EnableInClassList("loading", isLoading);
                button.EnableInClassList("playing", isPlaying);
                button.SetEnabled(voiceEnabled && !blocked);
                label.text = isLoading ? "Carico…" : (isPlaying ? "Ferma" : "Ascolta");
            }
        }

        void ClearAudioButtons()
        {
            for (int i = 0; i < audioButtons.Count; i++)
            {
                var (_, button, _, clicked) = audioButtons[i];
                if (button != null)
                {
                    button.clicked -= clicked;
                    UnregisterHoverAudio(button);
                }
            }
            audioButtons.Clear();
        }

        VisualElement AddMessage(string text, bool user, int exchangeIndex = -1)
        {
            var row = new VisualElement();
            row.AddToClassList("message");
            row.AddToClassList(user ? "user" : "assistant");
            var role = new Label(user ? "TU" : "GUIDA IA") { enableRichText = false };
            role.AddToClassList("message-role");
            row.Add(role);
            var body = new Label(text) { enableRichText = false };
            body.AddToClassList("message-text");
            row.Add(body);

            if (!user && exchangeIndex >= 0)
            {
                var group = new VisualElement();
                group.AddToClassList("message-group");
                group.Add(row);

                var actions = new VisualElement();
                actions.AddToClassList("message-actions");

                var audioButton = new Button();
                audioButton.AddToClassList("message-audio-btn");
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("message-audio-icon");
                var label = new Label("Ascolta") { enableRichText = false, pickingMode = PickingMode.Ignore };
                label.AddToClassList("message-audio-label");
                audioButton.Add(icon);
                audioButton.Add(label);

                int capturedIndex = exchangeIndex;
                Action onClicked = () =>
                {
                    if (!SettingsStore.VoiceSpeechEnabled) return;
                    MuseumUIAudio.PlayClick();
                    toggleMessageAudio?.Invoke(capturedIndex);
                };
                audioButton.clicked += onClicked;
                RegisterHoverAudio(audioButton);
                audioButtons.Add((capturedIndex, audioButton, label, onClicked));

                actions.Add(audioButton);
                group.Add(actions);
                messages.Add(group);
                return group;
            }

            messages.Add(row);
            return row;
        }

        void ScrollTo(VisualElement message)
        {
            if (message != null)
                message.schedule.Execute(() => { if (message.parent == messages) conversation.ScrollTo(message); });
        }

        public bool TryGetModelFrame(out Vector3 center, out float side)
        {
            center = default;
            side = 0;
            var frame = stage.contentRect;
            if (root.panel == null || !float.IsFinite(frame.width) || !float.IsFinite(frame.height) ||
                frame.width <= 0 || frame.height <= 0)
                return false;

            // Converte la cornice da coordinate UI a coordinate del mondo per l'animazione.
            var toWorld = document.transform.localToWorldMatrix * stage.worldTransform;
            center = toWorld.MultiplyPoint3x4(frame.center);
            var width = toWorld.MultiplyVector(Vector3.right * frame.width).magnitude;
            var height = toWorld.MultiplyVector(Vector3.up * frame.height).magnitude;
            side = Mathf.Min(width, height);
            return side > .001f;
        }

        public bool TryGetGrabBounds(out Bounds bounds)
        {
            bounds = default;
            var rect = handle.contentRect;
            if (handle.panel == null || !float.IsFinite(rect.width) || !float.IsFinite(rect.height) ||
                rect.width <= 0 || rect.height <= 0)
                return false;

            var matrix = handle.worldTransform;
            var center = matrix.MultiplyPoint3x4(rect.center);
            var width = matrix.MultiplyVector(Vector3.right * rect.width).magnitude;
            var height = matrix.MultiplyVector(Vector3.up * rect.height).magnitude;
            if (width <= .001f || height <= .001f) return false;

            const float thickness = .012f;
            // Il collider del titolo sporge dal documento per ricevere la presa XR.
            center.z -= thickness;
            bounds = new Bounds(center, new Vector3(width, height, thickness));
            return true;
        }

        public bool IsOverConversation(Vector3 hit)
        {
            if (conversation.panel == null) return false;
            var worldToView = (document.transform.localToWorldMatrix * conversation.worldTransform).inverse;
            return conversation.contentRect.Contains(worldToView.MultiplyPoint3x4(hit));
        }

        public void ScrollConversation(float amount)
        {
            var bar = conversation.verticalScroller;
            bar.value = Mathf.Clamp(bar.value + amount, bar.lowValue, bar.highValue);
        }

        public void SetGrabbed(bool grabbed)
        {
            handle.EnableInClassList("grabbed", grabbed);
            if (grabbed) ResetPointers();
        }

        void RegisterHoverAudio(VisualElement element) => element?.RegisterCallback<PointerEnterEvent>(OnControlHoverEnter);
        void UnregisterHoverAudio(VisualElement element) => element?.UnregisterCallback<PointerEnterEvent>(OnControlHoverEnter);

        void OnControlHoverEnter(PointerEnterEvent evt)
        {
            if (evt.currentTarget is VisualElement el && el.enabledInHierarchy && !el.ClassListContains("disabled"))
                MuseumUIAudio.PlayHover();
        }

        // Mantiene lo stesso puntatore durante il trascinamento, anche oltre il bordo della cornice.
        void OnPointerDown(PointerDownEvent evt)
        {
            if (transferring || evt.button != 0 || dragPointer != int.MinValue) return;
            dragPointer = evt.pointerId;
            lastPoint = evt.localPosition;
            stage.CapturePointer(dragPointer);
        }

        void OnPointerMove(PointerMoveEvent evt)
        {
            if (dragPointer != evt.pointerId) return;
            Vector2 point = evt.localPosition;
            var delta = point - lastPoint;
            lastPoint = point;
            rotate?.Invoke(new Vector2(-delta.x, -delta.y) * .25f);
        }

        void OnPointerUp(PointerUpEvent evt) { if (dragPointer == evt.pointerId) ReleasePointer(); }
        void OnPointerCancel(PointerCancelEvent evt) { if (dragPointer == evt.pointerId) ReleasePointer(); }
        void OnCaptureOut(PointerCaptureOutEvent evt) { if (dragPointer == evt.pointerId) dragPointer = int.MinValue; }

        void OnVoicePointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || voicePointer != int.MinValue || !CanStartVoice()) return;
            voicePointer = evt.pointerId;
            voiceCta.CapturePointer(voicePointer);
            beginVoice?.Invoke();
        }

        void OnVoicePointerUp(PointerUpEvent evt) { if (voicePointer == evt.pointerId) ReleaseVoicePointer(); }
        void OnVoicePointerCancel(PointerCancelEvent evt) { if (voicePointer == evt.pointerId) ReleaseVoicePointer(); }
        void OnVoiceCaptureOut(PointerCaptureOutEvent evt)
        {
            if (voicePointer != evt.pointerId) return;
            voicePointer = int.MinValue;
            endVoice?.Invoke();
        }

        void ResetPointers()
        {
            ReleasePointer();
            ReleaseVoicePointer();
        }

        void ReleasePointer()
        {
            int pointer = dragPointer;
            dragPointer = int.MinValue;
            if (pointer != int.MinValue && stage.HasPointerCapture(pointer))
                stage.ReleasePointer(pointer);
        }

        void ReleaseVoicePointer()
        {
            int pointer = voicePointer;
            voicePointer = int.MinValue;
            if (pointer == int.MinValue) return;
            if (voiceCta != null && voiceCta.HasPointerCapture(pointer))
                voiceCta.ReleasePointer(pointer);
            endVoice?.Invoke();
        }
    }
}
