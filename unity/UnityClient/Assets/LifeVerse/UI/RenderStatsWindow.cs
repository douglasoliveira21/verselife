using System;
using System.Globalization;
using System.Linq;
using System.Text;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Desenvolver › Renderização: what the world is drawing and loading now (LIRSS, phase 11), refreshed twice a second. Diagnosis only: it changes nothing. The objects that wait in the
    /// queue (with their class) and the ones that cost the most triangles help find what weighs on an island.
    /// </summary>
    public sealed class RenderStatsWindow : FloatingWindow
    {
        private readonly Func<WorldObjects> _objects; private readonly Func<Camera> _camera; private readonly Func<PlayerViews> _people;
        private readonly Label _numbers, _queue, _heavy; private float _fps;
        public string Text => _numbers.text;

        public RenderStatsWindow(UiRoot ui, Func<WorldObjects> objects, Func<Camera> camera, Func<PlayerViews> people) : base(ui, "render-stats", "Renderização", 420f, 560f, new Vector2(40, 100))
        {
            _objects = objects; _camera = camera; _people = people; SetIcon("chart");
            _numbers = UiKit.Text("", "lv-small"); _numbers.style.whiteSpace = WhiteSpace.Normal; Body.Add(_numbers);
            Body.Add(UiKit.Text("Fila (próximos)", "lv-bold", "lv-accent")); _queue = UiKit.Text("", "lv-small", "lv-muted"); _queue.style.whiteSpace = WhiteSpace.Normal; Body.Add(_queue);
            Body.Add(UiKit.Text("Mais pesados na tela", "lv-bold", "lv-accent")); _heavy = UiKit.Text("", "lv-small", "lv-muted"); _heavy.style.whiteSpace = WhiteSpace.Normal; Body.Add(_heavy);
            schedule.Execute(Refresh).Every(500); Refresh();
        }

        private static string N(double value, string format = "0") => value.ToString(format, CultureInfo.GetCultureInfo("pt-BR"));

        public void Refresh()
        {
            var delta = Time.unscaledDeltaTime; if (delta > 0f) _fps = _fps <= 0f ? 1f / delta : Mathf.Lerp(_fps, 1f / delta, .3f);
            var world = _objects(); var text = new StringBuilder();
            text.AppendLine("FPS " + N(_fps) + " · quadro " + N(AdaptiveBudget.AverageMs, "0.0") + " ms (processador ou placa, o maior) · ajuste automático: passo " + AdaptiveBudget.Step + " de 3");
            if (world != null)
            {
                var lod = world.LodCounts; var waiting = world.PendingByClass;
                text.AppendLine("Objetos: " + N(world.Count) + " · desenhados " + N(world.DrawnCount) + " · ocultos " + N(world.CulledCount) + " (pequenos demais " + N(world.TinyCount) + ") · na fila " + N(world.PendingCount));
                text.AppendLine("Fila por classe: P0 " + waiting[0] + " · P1 " + waiting[1] + " · P2 " + waiting[2] + " · P3 " + waiting[3] + " · último quadro " + N(world.QueueLastMs, "0.0") + " ms, pior " + N(world.QueueWorstMs, "0.0") + " ms · desenhados pela fila " + N(world.QueueBuilt));
                text.AppendLine("Detalhe: LOD0 " + lod[0] + " · LOD1 " + lod[1] + " · LOD2 " + lod[2] + " · LOD3 " + lod[3] + " · faces juntadas " + N(world.MergedObjects));
            }
            text.AppendLine("Imagens: " + WorldObjects.PicturesKnown + " · cheias " + WorldObjects.PicturesFull + " · lendo " + WorldObjects.PicturesReading + " · esperando " + WorldObjects.PicturesWaiting + " · memória " + N(WorldObjects.PictureMegabytes, "0.0") + " MB (cheias " + N(WorldObjects.FullPictureMegabytes, "0.0") + " de " + N(WorldObjects.PictureBudgetMb) + " MB)");
            text.AppendLine("Modelos importados: " + WorldObjects.SharedModels + " carregados, usados por " + WorldObjects.SharedModelUsers + " objetos · importações desde o início " + WorldObjects.ModelImports);
            var people = _people(); if (people != null) { var d = people.DetailCounts(); text.AppendLine("Avatares: " + people.Count + " · completos " + d[3] + " · reduzidos " + d[2] + " · simples " + d[1] + " · ocultos " + d[0] + " · poses feitas " + N(AvatarView.SkeletonTicks) + ", puladas " + N(AvatarView.SkeletonSkips)); }
            text.Append("Memória gráfica do jogo: " + N(UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576.0) + " MB · texturas na placa " + N(Texture.currentTextureMemory / 1048576.0) + " MB");
            _numbers.text = text.ToString();
            var camera = _camera();
            _queue.text = world == null || world.PendingCount == 0 ? "Nada esperando." : string.Join("\n", world.QueueTop(camera, 8).Select(q => q.Class + "  " + q.Name + "  " + N(q.Distance) + " m"));
            _heavy.text = world == null ? "" : string.Join("\n", world.Heaviest(6).Select(h => h.Name + "  " + N(h.Triangles) + " triângulos, " + h.Materials + " materiais"));
        }
    }
}
