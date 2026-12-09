using System;
using LifeVerse.Unity.Avatar;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The "Levantar" button of the HUD, in the middle at the bottom, over the bar, as in the Second Life viewer: on the screen while the avatar is seated (on a chair, the ground, by a script or in a vehicle),
    /// gone when it stands. It only shows <see cref="AvatarSeating"/>; pressing it (mouse, Enter or Space when it has the focus) asks to get up. While the island has not answered it waits, unavailable.
    /// It never takes the focus by itself, so the walking keys keep moving the camera.
    /// </summary>
    public sealed class StandButton : VisualElement
    {
        public const string Words = "Levantar", Waiting = "Levantando…";
        public readonly Button Button;
        /// <summary>How many times it was pressed (the self-check).</summary>
        public int Presses { get; private set; }

        public StandButton(Action press = null)
        {
            name = "stand-wrap"; AddToClassList("lv-stand-wrap"); AddToClassList("lv-stand-hidden"); pickingMode = PickingMode.Ignore;
            Button = UiKit.WithIcon(UiKit.Button(Words, () => { Presses++; Button.Blur(); press?.Invoke(); }, "lv-stand"), "stand", 22f); Button.name = "stand-up";
            Button.tooltip = "Levantar (X). Sentado, W A S D e as setas movem a câmera.";
            Add(Button);
        }

        public bool Shown => !ClassListContains("lv-stand-hidden");

        /// <summary>Follows the seating: shown while seated, unavailable while getting up.</summary>
        public void Show(AvatarSeating seating)
        {
            var shown = seating != null && seating.ShowsStandButton; EnableInClassList("lv-stand-hidden", !shown);
            var ready = shown && seating.CanStand; Button.SetEnabled(ready); Button.text = !shown || ready ? Words : Waiting;
            if (!shown && Button.panel != null && Button.panel.focusController?.focusedElement == Button) Button.Blur();
        }
    }
}
