using System;
using UnityEngine;

internal interface IFossilAnalysisView
{
    bool IsOverModel { get; }
    void Bind(Action close, Action recenter, Action<int> question, Action<Vector2> rotate, Action reset);
    void Unbind();
    void SetVisible(bool visible);
    void ShowResult(Texture image, string title, string description);
    void ShowDialogue(FossilDialogueSession session);
    void ReceiveError(string error);
    void SetWaiting();
    void SetVoiceStatus(string message, bool blocksQuestions);
    void SetTransferring(bool value);
    bool TryGetModelFrame(out Vector3 center, out float side);
}
