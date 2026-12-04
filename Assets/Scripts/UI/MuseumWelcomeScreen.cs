using System.Collections.Generic;
using FossilAR.UI;
using UnityEngine;
using UnityEngine.UIElements;

[DisallowMultipleComponent, RequireComponent(typeof(UIDocument))]
public sealed class MuseumWelcomeScreen : MonoBehaviour
{
    [SerializeField, Tooltip("Salta tutte le pagine introduttive durante lo sviluppo.")]
    bool skipWelcomeScreen;
    [SerializeField] Transform centerEye;

    UIDocument document;
    List<VisualElement> pages;
    Label continueLabel;
    int pageIndex;

    void Start()
    {
        document = GetComponent<UIDocument>();
        document.enabled = false;

        if (skipWelcomeScreen)
        {
            enabled = false;
            return;
        }

        if (!centerEye)
        {
            Debug.LogWarning("Assegna la camera del rig XR alla schermata di benvenuto.", this);
            enabled = false;
            return;
        }

        // Parent the panel before showing it so it follows the tracked camera from the first frame.
        transform.SetParent(centerEye, false);
        transform.SetLocalPositionAndRotation(new Vector3(0f, 0f, 1.1f), Quaternion.identity);
        document.enabled = true;

        var root = document.rootVisualElement;
        pages = root?.Query<VisualElement>(className: "welcome-page").ToList();
        continueLabel = root?.Q<Label>("welcome-continue");
        if (pages == null || pages.Count == 0 || continueLabel == null)
        {
            Debug.LogWarning("Le pagine introduttive di Museum non sono collegate al documento UI.", this);
            enabled = false;
            return;
        }

        ShowPage();
        MuseumUIAudio.PlayPanelOpen();
    }

    internal void Advance()
    {
        if (!isActiveAndEnabled || pages == null) return;
        if (++pageIndex < pages.Count)
        {
            MuseumUIAudio.PlayClick();
            ShowPage();
        }
        else
        {
            MuseumUIAudio.PlayConfirm();
            enabled = false;
        }
    }

    void ShowPage()
    {
        for (int i = 0; i < pages.Count; i++)
            pages[i].EnableInClassList("hidden", i != pageIndex);
        continueLabel.text = pageIndex == pages.Count - 1 ? "Entra nel museo" : "Continua";
    }

    void OnDisable()
    {
        if (document) document.enabled = false;
    }
}
