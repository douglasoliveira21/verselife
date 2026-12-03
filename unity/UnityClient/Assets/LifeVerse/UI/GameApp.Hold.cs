using System;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// "Segurar": the hand. The menu of an object that obeys physics offers it; from then on the person carries the object where they look (the wheel brings it closer or sends it farther),
    /// the left button throws it and G or Esc lets it go. The client only asks (about ten times a second, "hold" with the place) and shows what the island sends back: who may, how far, how heavy,
    /// how fast and when the hand opens by itself are all decided by the island (<see cref="GrabRules"/>).
    /// </summary>
    public sealed partial class GameApp
    {
        private Guid _holding; private int _holdEndFrame = -1; private float _holdClock, _holdDistance = GrabRules.DefaultHoldDistance;
        private Action<string> _holdRefusal;

        /// <summary>The object in the hand, or <see cref="Guid.Empty"/>.</summary>
        public Guid Holding => _holding;

        /// <summary>The words for a refusal of the hand.</summary>
        public static string HoldRefusalText(string code) => code switch
        {
            "grab_denied" => "Você não pode pegar este objeto: ele é de outra pessoa ou não está mais aqui.",
            "grab_far" => "Está longe demais: chegue mais perto.",
            "grab_heavy" => "Este objeto não pode ser levantado: é pesado demais (até 100 kg) ou não obedece à física.",
            "grab_taken" => "Outra pessoa já está segurando este objeto.",
            "grab_unavailable" => "Esta ilha não tem física.",
            _ => null,
        };

        public bool StartHolding(Guid id)
        {
            if (Client == null || Player == null || !Client.SendBuild(HandMessage("grab", id))) return false;
            StopHolding(false); _holding = id; _holdClock = 0f; _holdDistance = GrabRules.DefaultHoldDistance;
            _holdRefusal = code => { if (HoldRefusalText(code) is { } text) { Notices.Show(text, NoticeKind.Warn); StopHolding(false); } };
            Client.BuildRejected += _holdRefusal;
            Notices.Show("Segurando. Botão esquerdo arremessa, G ou Esc solta.", NoticeKind.Info); return true;
        }

        public void StopHolding(bool throwIt)
        {
            if (_holding == Guid.Empty) return;
            var id = _holding; _holding = Guid.Empty; _holdEndFrame = Time.frameCount;   // the click that threw it is not also a click on the world
            if (_holdRefusal != null && Client != null) Client.BuildRejected -= _holdRefusal; _holdRefusal = null;
            if (Client == null) return;
            if (throwIt && Follow?.Camera != null) { var forward = GameSpace.ToGame(Follow.Camera.transform.forward); Client.SendBuild(HandMessage("throw", id, null, new[] { forward.x, forward.y + .15f, forward.z }, 10f)); }
            else Client.SendBuild(HandMessage("drop", id));
        }

        private static string HandMessage(string operation, Guid id, float[] point = null, float[] direction = null, float speed = 0f)
        {
            string N(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture); string List(float[] values) => values == null ? "null" : "[" + string.Join(",", Array.ConvertAll(values, N)) + "]";
            return "{\"operation\":\"" + operation + "\",\"objectId\":\"" + id + "\",\"expectedRevision\":0,\"point\":" + List(point) + ",\"direction\":" + List(direction) + ",\"speed\":" + N(speed) + "}";
        }

        /// <summary>Every frame while something is in the hand: keeps the island told where the hand is, and reads the keys that throw and let go.</summary>
        private void HoldTick()
        {
            if (_holding == Guid.Empty) return;
            if (Client == null || Player == null || Follow?.Camera == null || Player.State.Seated) { StopHolding(false); return; }
            var keyboard = Keyboard.current; var mouse = Mouse.current; var typing = Hud != null && Hud.Chat.Typing;
            if (!typing && keyboard != null && (keyboard.gKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)) { StopHolding(false); return; }
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !UiKit.IsOver(Ui.Root, mouse.position.ReadValue())) { StopHolding(true); return; }
            if (mouse != null && !UiKit.IsOver(Ui.Root, mouse.position.ReadValue())) _holdDistance = Mathf.Clamp(_holdDistance + mouse.scroll.ReadValue().y * .002f, GrabRules.MinHoldDistance, GrabRules.HoldDistance);
            _holdClock += Time.unscaledDeltaTime; if (_holdClock < GrabRules.UpdateEvery) return; _holdClock = 0f;
            var feet = Player.GamePosition; var forward = GameSpace.ToGame(Follow.Camera.transform.forward).normalized;
            var point = feet + Vector3.up * GrabRules.ChestHeight + forward * _holdDistance;
            Client.SendBuild(HandMessage("hold", _holding, new[] { point.x, point.y, point.z }));
        }
    }
}
