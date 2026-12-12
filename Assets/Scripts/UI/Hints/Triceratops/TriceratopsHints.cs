using System.Collections.Generic;
using FossilAR.Triceratops;
using FossilAR.UI.Shared;
using UnityEngine;

namespace FossilAR.UI.Hints
{
    internal sealed class TriceratopsHints
    {
        private Transform cachedEye;

        // Indica di pulire un osso vicino alla pedana, oppure di rilasciarlo se è pronto per il montaggio.
        internal void Update(TriceratopsStation station, IReadOnlyList<FossilAssemblyPiece> pieces, TriceratopsSocket[] sockets)
        {
            if (HintManager.IsAnalysisPanelOpen)
                return;
            var eye = HintVisuals.ResolveEye(ref cachedEye);
            if (!eye)
                return;
            for (int i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                if (piece == null || piece.IsPlaced || piece.Grab == null || !piece.Grab.isSelected)
                    continue;
                Vector3 piecePos = piece.AssemblyPivot != null ? piece.AssemblyPivot.position : piece.transform.position;
                if (!piece.IsClean)
                {
                    TriceratopsSocket closest = null;
                    float bestSq = float.PositiveInfinity;
                    for (int s = 0; s < sockets.Length; s++)
                    {
                        var socket = sockets[s];
                        if (socket == null || socket.IsFilled || socket.Anchor == null)
                            continue;
                        float radius = socket.Matches(piece) ? Mathf.Max(socket.SnapDistance + .30f, .65f) : Mathf.Max(socket.SnapDistance + .20f, .55f);
                        float sq = (piecePos - socket.Anchor.position).sqrMagnitude;
                        if (sq <= radius * radius && sq < bestSq)
                        {
                            bestSq = sq;
                            closest = socket;
                        }
                    }

                    if (closest != null)
                    {
                        Vector3 anchor = Vector3.Lerp(piecePos, closest.Anchor.position, .45f) + Vector3.up * .20f;
                        HintManager.SubmitStationHint(station, ContextualHintPriority.StationBlocker, anchor, eye, badge: "!", message: "Pulisci prima col pennello", tone: ContextualHintTone.Alert, maxAlpha: 1f);
                    }

                    continue;
                }

                for (int s = 0; s < sockets.Length; s++)
                {
                    var socket = sockets[s];
                    if (socket == null || socket.IsFilled || !socket.InRange(piece))
                        continue;
                    HintManager.GetTriceratopsMountCue(out var cueText, out var cueAlpha);
                    Vector3 anchor = Vector3.Lerp(piecePos, socket.Anchor.position, .45f) + Vector3.up * .20f;
                    HintManager.SubmitStationHint(
                        station,
                        ContextualHintPriority.StationAction,
                        anchor,
                        eye,
                        badge: "GRIP",
                        message: cueText,
                        tone: ContextualHintTone.Positive,
                        maxAlpha: cueAlpha,
                        gripReleaseInteractor: piece.Grab.interactorsSelecting[0]);
                    break;
                }
            }
        }
    }
}
