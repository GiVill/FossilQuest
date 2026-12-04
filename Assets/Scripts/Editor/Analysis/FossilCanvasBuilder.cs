using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>Creates the editable Canvas prefab once; existing artist edits are preserved.</summary>
public static class FossilCanvasBuilder
{
    public const string PrefabPath = "Assets/Prefabs/UI/FossilAnalysisCanvas.prefab";
    static TMP_FontAsset font;
    internal static readonly Color Ink = new Color(.91f, .95f, .96f);
    internal static readonly Color Muted = new Color(.63f, .74f, .78f);
    internal static readonly Color Accent = new Color(.81f, .68f, .43f);
    [MenuItem("Tools/FossilAR/Seleziona prefab Canvas analisi")]
    public static void SelectPrefab() { Selection.activeObject = EnsurePrefab(); EditorGUIUtility.PingObject(Selection.activeObject); }
    public static GameObject EnsurePrefab()
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (existing) return existing;
        Directory.CreateDirectory("Assets/Prefabs/UI"); AssetDatabase.Refresh();
        var root = new GameObject("FossilAnalysisCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup), typeof(TrackedDeviceGraphicRaycaster), typeof(FossilMuseumView));
        try
        {
            root.layer = 5;
            var rt = root.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(1440, 960); rt.localScale = Vector3.one * .001f;
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 20;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            root.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10;
            var raycaster = root.GetComponent<TrackedDeviceGraphicRaycaster>(); raycaster.ignoreReversedGraphics = true;
            raycaster.checkFor2DOcclusion = false; raycaster.checkFor3DOcclusion = false;
            var view = root.GetComponent<FossilMuseumView>(); view.canvas = canvas; view.visibility = root.GetComponent<CanvasGroup>();
            Panel("Background", rt, 0, 0, 1440, 960, new Color(.035f, .065f, .085f));
            Panel("Accent", rt, 0, 0, 1440, 4, Accent);
            Text("Brand", rt, "FOSSILREVIVE  /  GUIDA AL REPERTO", 32, 23, 1000, 30, 22, Accent);
            Text("Heading", rt, "Osserva. Esplora. Scopri.", 32, 57, 1050, 48, 38, Ink);
            view.recenterButton = Button("Centra", rt, "Centra", 1144, 28, 124, 64, 26);
            view.closeButton = Button("Chiudi", rt, "Chiudi  B", 1280, 28, 128, 64, 26);
            var left = Panel("Reperto", rt, 24, 124, 440, 744, new Color(.055f, .10f, .13f));
            view.specimenTitle = Text("Nome reperto", left, "Reperto selezionato", 20, 20, 400, 55, 34, Ink);
            Text("Categoria", left, "SCHELETRO DI TRICERATOPS", 20, 82, 400, 30, 20, Muted);
            var model = Rect("Modello ruotabile", left, 20, 126, 400, 400);
            view.specimen = model.gameObject.AddComponent<RawImage>(); view.specimen.color = Color.clear;
            view.modelInput = model.gameObject.AddComponent<FossilModelViewport>();
            Text("Come ruotare", left, "Trascina con il grilletto per ruotare", 20, 540, 400, 64, 25, Muted);
            view.rotationButtons = new[] {
                Button("Ruota sinistra", left, "<", 20, 618, 68, 64, 30),
                Button("Ruota destra", left, ">", 96, 618, 68, 64, 30),
                Button("Ruota alto", left, "Su", 172, 618, 68, 64, 26),
                Button("Ruota basso", left, "Giù", 248, 618, 68, 64, 26),
                Button("Reset rotazione", left, "Reset", 324, 618, 96, 64, 24) };
            var right = Panel("Dialogo", rt, 488, 124, 928, 744, new Color(.055f, .09f, .115f));
            Text("Titolo chat", right, "La guida racconta", 24, 20, 880, 48, 36, Ink);
            var scrollRect = Rect("Conversazione", right, 24, 88, 880, 362);
            var viewport = Rect("Viewport", scrollRect, 0, 0, 880, 362);
            viewport.gameObject.AddComponent<Image>().color = new Color(.04f, .075f, .095f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Messaggi", viewport, 0, 0, 880, 0);
            content.anchorMax = Vector2.one; content.anchorMin = new Vector2(0, 1); content.sizeDelta = Vector2.zero;
            var list = content.gameObject.AddComponent<VerticalLayoutGroup>(); list.spacing = 16;
            list.childControlHeight = true; list.childControlWidth = true; list.childForceExpandHeight = false; list.childForceExpandWidth = true;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = scrollRect.gameObject.AddComponent<ScrollRect>(); scroll.content = content; scroll.viewport = viewport;
            scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.inertia = false; scroll.scrollSensitivity = 38;
            view.conversation = scroll; view.messageContent = content;
            view.messageTemplate = Message(content);
            view.progress = Text("Progresso", right, "Esplora il reperto  /  0 di 3", 24, 470, 880, 34, 25, Accent);
            view.questionButtons = new Button[FossilDialogueSession.QuestionCount];
            for (int i = 0; i < view.questionButtons.Length; i++)
                view.questionButtons[i] = Button("Domanda " + (i + 1), right, FossilDialogueSession.GetLabel(i), 24, 516 + 72 * i, 880, 60, 28);
            view.introductionButton = Button("Riprova analisi iniziale", rt, "Analizza reperto", 24, 884, 440, 56, 25);
            view.status = Text("Stato e comandi", rt, "Grilletto: seleziona o ruota  /  Stick: scorri\nB: chiudi  /  X: centra", 488, 882, 928, 64, 22, Muted);
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { Object.DestroyImmediate(root); }
    }
    internal static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.gameObject.layer = 5;
        rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height); return rect;
    }
    internal static RectTransform Panel(string name, Transform parent, float x, float y, float width, float height, Color color)
    { var rect = Rect(name, parent, x, y, width, height); var image = rect.gameObject.AddComponent<Image>(); image.color = color; image.raycastTarget = false; return rect; }
    internal static TMP_Text Text(string name, Transform parent, string text, float x, float y, float width, float height, float size, Color color)
    {
        if (!font) font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        if (!font) throw new System.InvalidOperationException("Font TMP del progetto mancante.");
        var rect = Rect(name, parent, x, y, width, height); var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font; label.fontSize = size; label.text = text; label.color = color; label.richText = false;
        label.enableAutoSizing = false; label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Overflow; label.raycastTarget = false; label.extraPadding = true;
        return label;
    }
    internal static Button Button(string name, Transform parent, string title, float x, float y, float width, float height, float size)
    {
        var rect = Panel(name, parent, x, y, width, height, Color.white); var image = rect.GetComponent<Image>(); image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        var colors = button.colors; colors.normalColor = new Color(.13f, .22f, .27f); colors.highlightedColor = new Color(.23f, .38f, .43f);
        colors.pressedColor = new Color(.29f, .46f, .50f); colors.selectedColor = colors.normalColor; colors.disabledColor = new Color(.075f, .12f, .15f);
        colors.fadeDuration = .08f; button.colors = colors;
        float padding = width < 150 ? 8 : 16;
        var label = Text("Testo", rect, title, padding, 4, width - 2 * padding, height - 8, size, Ink);
        label.alignment = width < 150 ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft;
        return button;
    }
    static FossilChatMessage Message(RectTransform content)
    {
        var rect = Panel("Template messaggio", content, 0, 0, 880, 200, new Color(.10f, .15f, .18f));
        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>(); layout.padding = new RectOffset(22, 22, 16, 20); layout.spacing = 8;
        layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandHeight = false; layout.childForceExpandWidth = true;
        var role = Text("Ruolo", rect, "GUIDA IA", 0, 0, 836, 28, 20, Accent);
        role.gameObject.AddComponent<LayoutElement>().preferredHeight = 28;
        var body = Text("Risposta", rect, "Ogni osso racconta una storia. Qui potrai leggere la descrizione del reperto e gli approfondimenti della guida.\n\nPunta una domanda con il controller e premi il grilletto. Scorri la conversazione con lo stick.", 0, 0, 836, 200, 32, Ink);
        body.lineSpacing = 8;
        var bubble = rect.gameObject.AddComponent<FossilChatMessage>(); bubble.body = body; bubble.role = role; bubble.background = rect.GetComponent<Image>(); return bubble;
    }
}
