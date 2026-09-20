using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

/// <summary>Shows the capture result and controls placement and right-controller interaction.</summary>
[RequireComponent(typeof(UIDocument))]
public sealed class FossilMuseumPreview : MonoBehaviour
{
    [Header("Collegamenti")]
    public Transform centerEye;
    public Transform rightController;
    public FossilPhotoCapture capture;
    [Header("Posizione e dimensione")]
    [Tooltip("Distanza di apertura dal visore, in metri.")]
    [Range(0.6f, 2.5f)] public float distance = 1.35f;
    [Tooltip("Scala del pannello. Puoi modificarla anche in Play.")]
    [Range(0.6f, 1.6f)] public float panelScale = 1f;
    [Tooltip("Velocita di inseguimento mentre tieni il grip. Valori alti: meno ritardo.")]
    [Range(5, 40)] public float moveSmoothing = 22;
    [Header("Controller")]
    [Range(1, 8)] public float rayLength = 4;
    [Range(100, 1200)] public float scrollSpeed = 500;
    [Tooltip("Mostra nel pannello il valore del grilletto e il pulsante puntato.")]
    public bool showPointerDiagnostics;
    private FossilMuseumView view;
    private UIDocument document;
    private UIRenderer uiRenderer;
    private LineRenderer rayLine;
    private Material rayMaterial;
    private bool triggerHeld;
    private bool gripHeld;
    private bool dragging;
    private Vector3 grabOffset;
    private Quaternion grabRotation;
    public bool IsVisible { get; private set; }

    private void OnEnable()
    {
        document = GetComponent<UIDocument>();
        if (!document.visualTreeAsset || !document.panelSettings) return;
        document.pivot = Pivot.Center;
        document.pivotReferenceSize = PivotReferenceSize.Layout;
        document.worldSpaceSizeMode = UIDocument.WorldSpaceSizeMode.Fixed;
        document.worldSpaceSize = new Vector2(1200, 720);
        transform.localScale = Vector3.one * panelScale;
        view = new FossilMuseumView(document.rootVisualElement, Recenter, AskQuestion, CloseResult);
        document.rootVisualElement.style.display = DisplayStyle.None;
        IsVisible = false;
        ConfigureRenderer();
    }

    private void ConfigureRenderer()
    {
        if (!uiRenderer) uiRenderer = GetComponent<UIRenderer>();
        if (!uiRenderer) return;
        uiRenderer.shadowCastingMode = ShadowCastingMode.Off;
        uiRenderer.receiveShadows = false;
        uiRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    public void ShowPhoto(Texture photo)
    {
        if (view == null) return;
        IsVisible = true;
        document.rootVisualElement.style.display = DisplayStyle.Flex;
        view.ShowResult(photo, "Foto acquisita", "Sto osservando la foto…");
        view.SetWaiting();
        Recenter();
        ConfigureRenderer();
    }

    public void ReceiveAnswer(string answer) { if (IsVisible) view?.ReceiveAnswer(answer); }
    private void AskQuestion(string question)
    {
        if (capture) capture.AskAboutPhoto(question, ReceiveAnswer);
        else ReceiveAnswer("Collega FossilPhotoCapture per analizzare la foto.");
    }

    public void CloseResult()
    {
        if (capture) capture.CancelPendingAnalysis();
        IsVisible = false;
        dragging = triggerHeld = gripHeld = false;
        var root = document ? document.rootVisualElement : null;
        if (root != null) root.style.display = DisplayStyle.None;
        if (rayLine) rayLine.enabled = false;
    }

    public void Recenter()
    {
        if (!centerEye) return;
        dragging = false;
        // Face the gaze direction but keep the text level, even if the head is tilted sideways.
        transform.SetPositionAndRotation(centerEye.position + centerEye.forward * distance,
            Quaternion.LookRotation(centerEye.forward, Vector3.up));
        view?.AnimateEntrance();
    }

    private void LateUpdate()
    {
        if (view == null || !IsVisible) return;
        ConfigureRenderer();
        transform.localScale = Vector3.one * Mathf.Clamp(panelScale, 0.6f, 1.6f);
        if (OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.RTouch)) { CloseResult(); return; }
        if (OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.LTouch)) Recenter();
        if (!rightController || !OVRInput.IsControllerConnected(OVRInput.Controller.RTouch))
        {
            dragging = triggerHeld = gripHeld = false;
            if (rayLine) rayLine.enabled = false;
            view.PointAt(new Vector2(-10000, -10000), false);
            view.SetPointerVisible(false);
            return;
        }
        var stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.RTouch);
        if (Mathf.Abs(stick.x) < 0.2f) stick.x = 0;
        if (Mathf.Abs(stick.y) < 0.2f) stick.y = 0;
        float trigger = OVRInput.Get(OVRInput.RawAxis1D.RIndexTrigger, OVRInput.Controller.RTouch);
        float grip = OVRInput.Get(OVRInput.RawAxis1D.RHandTrigger, OVRInput.Controller.RTouch);
        bool click = !triggerHeld && trigger >= 0.65f;
        bool startGrab = !gripHeld && grip >= 0.65f;
        if (trigger >= 0.65f) triggerHeld = true;
        else if (trigger <= 0.25f) triggerHeld = false;
        if (grip >= 0.65f) gripHeld = true;
        else if (grip <= 0.25f) { gripHeld = false; dragging = false; }

        var ray = new Ray(rightController.position, rightController.forward);
        bool hit = TryPanelHit(ray, out Vector2 point, out Vector3 endpoint);
        if (startGrab && hit)
        {
            dragging = true;
            grabOffset = Quaternion.Inverse(rightController.rotation) * (transform.position - rightController.position);
            grabRotation = Quaternion.Inverse(rightController.rotation) * transform.rotation;
        }
        if (dragging)
        {
            panelScale = Mathf.Clamp(panelScale + stick.x * Time.unscaledDeltaTime * 0.45f, 0.6f, 1.6f);
            grabOffset.z = Mathf.Clamp(grabOffset.z + stick.y * Time.unscaledDeltaTime * 0.6f, 0.35f, 3f);
            float blend = 1 - Mathf.Exp(-moveSmoothing * Time.unscaledDeltaTime);
            transform.position = Vector3.Lerp(transform.position, rightController.position + rightController.rotation * grabOffset, blend);
            transform.rotation = Quaternion.Slerp(transform.rotation, rightController.rotation * grabRotation, blend);
            view.PointAt(new Vector2(-10000, -10000), false);
            view.SetPointerVisible(false);
        }
        else
        {
            view.ScrollContent(new Vector2(stick.x, -stick.y) * (scrollSpeed * Time.unscaledDeltaTime));
            view.PointAt(hit ? point : new Vector2(-10000, -10000), click && hit);
            view.SetPointerVisible(hit, point);
        }
        if (!IsVisible) return; // The pointed button can close the panel.
        DrawRay(ray.origin, endpoint, hit);
        view.SetInteractionHint(showPointerDiagnostics
            ? "Trigger " + trigger.ToString("F2") + " | " + (hit ? "UI " + point.ToString("F0") : "Fuori pannello") + " | " + view.HoveredButton
            : dragging ? "Grip: sposta · Stick su/giu: distanza · Stick destra/sinistra: dimensione"
            : "Grilletto: seleziona · Grip: sposta · Stick: scorri · B: chiudi · X: centra");
    }

    private bool TryPanelHit(Ray ray, out Vector2 point, out Vector3 endpoint)
    {
        point = new Vector2(-10000, -10000);
        endpoint = ray.GetPoint(rayLength);
        var root = document.rootVisualElement;
        if (root == null || root.panel == null) return false;
        // Unity 6.3 stores pixel scaling, Y flip and pivot in the root VE's 3D transform.
        // Keep all three coordinates: flattening early loses the plane orientation.
        var uiToWorld = transform.localToWorldMatrix * root.worldTransform;
        var worldToUi = uiToWorld.inverse;
        var origin = worldToUi.MultiplyPoint3x4(ray.origin);
        var direction = worldToUi.MultiplyVector(ray.direction);
        if (Mathf.Abs(direction.z) < 0.00001f) return false;
        float length = -origin.z / direction.z;
        if (length < 0 || length > rayLength) return false;
        Vector3 local = origin + direction * length;
        point = new Vector2(local.x, local.y);
        if (!new Rect(Vector2.zero, root.layout.size).Contains(point)) return false;
        endpoint = ray.GetPoint(length);
        return true;
    }

    private void DrawRay(Vector3 origin, Vector3 endpoint, bool hit)
    {
        if (!rayLine)
        {
            rayLine = new GameObject("UI controller ray").AddComponent<LineRenderer>();
            rayLine.transform.SetParent(transform, false);
            rayMaterial = new Material(Shader.Find("Sprites/Default"));
            rayLine.sharedMaterial = rayMaterial;
            rayLine.positionCount = 2;
            rayLine.useWorldSpace = true;
            rayLine.startWidth = 0.0015f;
            rayLine.endWidth = 0.002f;
            rayLine.shadowCastingMode = ShadowCastingMode.Off;
            rayLine.receiveShadows = false;
            rayLine.generateLightingData = false;
            rayLine.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }
        rayLine.startColor = rayLine.endColor = hit ? new Color(0.65f, 0.9f, 1) : new Color(0.35f, 0.65f, 0.85f);
        rayLine.enabled = true;
        // End slightly before the surface to avoid depth fighting at the intersection.
        rayLine.SetPosition(0, origin);
        rayLine.SetPosition(1, Vector3.MoveTowards(endpoint, origin, 0.003f));
    }

    private void OnDisable()
    {
        CloseResult();
        view?.Dispose();
        view = null;
        if (rayLine) Destroy(rayLine.gameObject);
        if (rayMaterial) Destroy(rayMaterial);
    }
}
