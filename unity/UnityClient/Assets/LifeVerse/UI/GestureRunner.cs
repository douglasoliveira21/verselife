using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>Does the steps of a gesture in order on the person's avatar (animations of the game, lines in the chat, waits). Used by the inventory and by the chat triggers.</summary>
    public static class GestureRunner
    {
        public static void Run(ApiContext context, IReadOnlyList<GestureStep> steps, VisualElement host, Action<string, bool> say)
        {
            void Go(int i)
            {
                if (i >= steps.Count) return; var step = steps[i];
                switch (step.Type)
                {
                    case "animation": if (!context.PlayGesture(step.Value)) { say("Não deu para fazer o gesto agora (entre numa ilha e fique em pé).", true); return; } Go(i + 1); break;
                    case "chat": if (!context.SayInChat(step.Value)) { say("Sem conexão com a ilha: a fala do gesto não foi enviada.", true); return; } Go(i + 1); break;
                    case "wait": host.schedule.Execute(() => Go(i + 1)).ExecuteLater((long)(step.Seconds * 1000f)); break;
                }
            }
            Go(0);
        }
    }
}
