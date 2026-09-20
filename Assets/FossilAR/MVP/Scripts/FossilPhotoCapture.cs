using System;
using System.Collections.Generic;
using Meta.XR;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Capture a square photo and send it to OpenRouter on explicit button press.</summary>
[RequireComponent(typeof(OpenRouterPhotoClient))]
public sealed class FossilPhotoCapture : MonoBehaviour
{
    public FossilMuseumPreview resultUI;
    [SerializeField] private PassthroughCameraAccess cameraAccess;
    [SerializeField] private Transform centerEye;
    [SerializeField, Range(0.15f, 0.65f)] private float squareSize = 0.4f;
    [Tooltip("Approximate distance to the object, in metres. Controls reticle alignment.")]
    [SerializeField, Min(0.3f)] private float selectionDistance = 1f;

    public Texture2D LastPhoto { get; private set; }
    private LineRenderer outline;
    private Material outlineMaterial;
    private GameObject panel;
    private RawImage preview;
    private Text status;
    private RectInt crop;
    private bool ready;
    private OpenRouterPhotoClient client;
    private readonly List<string> pages = new List<string>();
    private int page;
    private bool showIdle = true;

    private void Start()
    {
        client = GetComponent<OpenRouterPhotoClient>();
        if (!client) client = gameObject.AddComponent<OpenRouterPhotoClient>();
        if (!cameraAccess || !centerEye)
        {
            Debug.LogError("Assign Camera Access and Center Eye to FossilPhotoCapture.", this);
            enabled = false;
            return;
        }

        outline = new GameObject("Photo selection").AddComponent<LineRenderer>();
        outline.transform.SetParent(transform, false);
        outlineMaterial = new Material(Shader.Find("Sprites/Default"));
        outline.sharedMaterial = outlineMaterial;
        outline.useWorldSpace = true;
        outline.loop = true;
        outline.positionCount = 4;
        outline.startWidth = outline.endWidth = 0.003f;
        outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        outline.receiveShadows = false;
        outline.startColor = outline.endColor = Color.green;
        outline.enabled = false;

        if (resultUI) return; // The result UI owns presentation; retain only camera selection here.

        panel = new GameObject("Photo preview UI", typeof(RectTransform), typeof(Canvas));
        panel.transform.SetParent(centerEye, false);
        panel.transform.localPosition = new Vector3(0, -0.32f, 1f);
        panel.transform.localScale = Vector3.one * 0.001f;
        panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        panel.GetComponent<RectTransform>().sizeDelta = new Vector2(820, 340);

        var background = MakeUI<Image>("Background", panel.transform, Vector2.zero, new Vector2(820, 340));
        background.color = new Color(0.025f, 0.035f, 0.045f, 0.95f);
        preview = MakeUI<RawImage>("Captured photo", panel.transform, new Vector2(-290, 0), new Vector2(210, 210));
        preview.enabled = false;
        status = MakeUI<Text>("Instructions", panel.transform, new Vector2(110, 0), new Vector2(550, 300));
        status.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        status.fontSize = 22;
        status.supportRichText = false;
        status.color = Color.white;
        status.alignment = TextAnchor.MiddleLeft;
        status.text = "Attendo la camera...\n\nA: scatta e invia a OpenRouter";
    }

    private static T MakeUI<T>(string objectName, Transform parent, Vector2 position, Vector2 size) where T : Graphic
    {
        var obj = new GameObject(objectName, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        var rect = obj.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        var graphic = obj.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    private void LateUpdate()
    {
        if (!resultUI && OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.RTouch) && !client.IsBusy)
        {
            if (pages.Count > 1) { page = (page + 1) % pages.Count; ShowPage(); }
            else ClearPhoto();
        }
        ready = cameraAccess && cameraAccess.isActiveAndEnabled && cameraAccess.IsPlaying;
        outline.enabled = ready && !(resultUI && resultUI.IsVisible);
        if (resultUI && resultUI.IsVisible) return;
        if (!ready) return;

        // Define a square in sensor pixels, then project its corners into the world.
        // This avoids treating the eye viewport as the camera sensor viewport.
        var resolution = cameraAccess.CurrentResolution;
        if (resolution.x <= 0 || resolution.y <= 0) { ready = false; return; }
        var pose = cameraAccess.GetCameraPose();
        var target = centerEye.position + centerEye.forward * selectionDistance;
        var uv = cameraAccess.WorldToViewportPoint(target, pose);
        int side = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(resolution.x, resolution.y) * squareSize), 1, Mathf.Min(resolution.x, resolution.y));
        int x = Mathf.Clamp(Mathf.RoundToInt(uv.x * resolution.x - side * 0.5f), 0, resolution.x - side);
        int y = Mathf.Clamp(Mathf.RoundToInt(uv.y * resolution.y - side * 0.5f), 0, resolution.y - side);
        crop = new RectInt(x, y, side, side);
        SetCorner(0, x, y, resolution, pose);
        SetCorner(1, x + side, y, resolution, pose);
        SetCorner(2, x + side, y + side, resolution, pose);
        SetCorner(3, x, y + side, resolution, pose);

        if (showIdle && status) status.text = "Inquadra nel quadrato.\n\nA: scatta e invia a OpenRouter\nLa foto sara analizzata online.";
        if (OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.RTouch)) Capture();
    }

    private void SetCorner(int index, int x, int y, Vector2Int resolution, Pose pose)
    {
        var ray = cameraAccess.ViewportPointToRay(new Vector2((float)x / resolution.x, (float)y / resolution.y), pose);
        var forward = pose.rotation * Vector3.forward;
        float length = selectionDistance / Mathf.Max(0.01f, Vector3.Dot(ray.direction, forward));
        outline.SetPosition(index, ray.GetPoint(length));
    }

    [ContextMenu("Capture photo (Play mode)")]
    public void Capture()
    {
        if (!Application.isPlaying || !ready || crop.width == 0 || client.IsBusy) return;
        if (!client.isActiveAndEnabled) { ShowResponse("Attiva il componente Open Router Photo Client."); return; }
        if (!client.HasApiKey) { ShowResponse("Inserisci la chiave in ApiKeyInCode nel file OpenRouterPhotoClient.cs, salva e riavvia Play."); return; }
        Texture2D photo = null;
        try
        {
            // Read back only on button press. No per-frame CPU copies.
            var pixels = cameraAccess.GetColors();
            var resolution = cameraAccess.CurrentResolution;
            if (!pixels.IsCreated || pixels.Length != resolution.x * resolution.y)
                throw new InvalidOperationException("Camera frame unavailable.");
            var selected = new Color32[crop.width * crop.height];
            for (int row = 0; row < crop.height; row++)
                for (int column = 0; column < crop.width; column++)
                    selected[row * crop.width + column] = pixels[(crop.y + row) * resolution.x + crop.x + column];
            photo = new Texture2D(crop.width, crop.height, TextureFormat.RGBA32, false);
            photo.SetPixels32(selected);
            photo.Apply(false, false);
            ClearPhoto();
            LastPhoto = photo;
            if (preview) { preview.texture = LastPhoto; preview.enabled = true; }
            showIdle = false;
            if (resultUI) resultUI.ShowPhoto(LastPhoto);
            else status.text = "Analisi in corso...\n\nFoto inviata a OpenRouter.\nAttendi la risposta (max 90 s).";
            client.Analyze(LastPhoto, ShowResponse);
        }
        catch (Exception exception)
        {
            if (photo && photo != LastPhoto) Destroy(photo);
            ShowResponse("Scatto non riuscito.\nControlla la Console.");
            Debug.LogException(exception, this);
        }
    }

    public void ClearPhoto()
    {
        if (client && client.IsBusy) return;
        pages.Clear();
        page = 0;
        showIdle = true;
        if (preview) { preview.texture = null; preview.enabled = false; }
        if (LastPhoto) Destroy(LastPhoto);
        LastPhoto = null;
    }

    private void ShowResponse(string response)
    {
        if (resultUI)
        {
            if (LastPhoto) resultUI.ReceiveAnswer(response);
            else Debug.LogWarning(response, this);
            return;
        }
        showIdle = false;
        pages.Clear();
        // Normalize whitespace to keep model formatting from overflowing the panel.
        var words = response.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        string current = "";
        foreach (var word in words)
        {
            if (current.Length + word.Length > 420 && current.Length > 0)
            { pages.Add(current); current = ""; }
            current += (current.Length > 0 ? " " : "") + word;
        }
        if (current.Length > 0) pages.Add(current);
        if (pages.Count == 0) pages.Add("Nessuna risposta ricevuta.");
        page = 0;
        ShowPage();
    }

    private void ShowPage()
    {
        status.text = pages[page] + "\n\nA: nuova analisi | B: " +
            (pages.Count > 1 ? "pagina successiva (" + (page + 1) + "/" + pages.Count + ")" : "cancella");
    }

    public void AskAboutPhoto(string question, Action<string> completed)
    {
        if (!client || !client.isActiveAndEnabled || !LastPhoto) { completed("Scatta una nuova foto per continuare."); return; }
        if (client.IsBusy) { completed("Attendi il completamento dell'analisi corrente."); return; }
        client.Analyze(LastPhoto, completed, question);
    }

    public void CancelPendingAnalysis() { if (client) client.Cancel(); }

    private void OnDisable()
    {
        if (client && client.IsBusy)
        {
            client.Cancel();
            if (status) ShowResponse("Analisi interrotta. Premi A per un nuovo scatto.");
        }
        if (outline) outline.enabled = false;
        if (panel) panel.SetActive(false);
    }

    private void OnEnable()
    {
        if (panel) panel.SetActive(true);
    }

    private void OnDestroy()
    {
        ClearPhoto();
        if (panel) Destroy(panel);
        if (outlineMaterial) Destroy(outlineMaterial);
    }
}
