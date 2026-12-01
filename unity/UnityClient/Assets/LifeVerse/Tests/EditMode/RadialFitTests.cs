using System.Collections.Generic;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The words of the radial menu stay inside their slices, at every size of the ring, and long words make the ring bigger instead of the font smaller.</summary>
    public sealed class RadialFitTests
    {
        [TearDown] public void Reset() => RadialMenu.Scale = 1f;

        [TestCase(.6f, 8)] [TestCase(1f, 8)] [TestCase(1.5f, 8)] [TestCase(1f, 3)] [TestCase(1f, 5)]
        public void ALabelBoxIsNoWiderThanItsSliceNorThickerThanTheRing(float scale, int count)
        {
            RadialMenu.Scale = scale;
            var box = RadialMenu.LabelBox(count, RadialMenu.Inner, RadialMenu.Outer);
            var middle = (RadialMenu.Inner + RadialMenu.Outer) / 2f; var chord = 2f * middle * Mathf.Sin(Mathf.PI / count);
            Assert.LessOrEqual(box.y, RadialMenu.Outer - RadialMenu.Inner, "fits the thickness of the ring");
            if (count >= 3 && chord * .9f >= 56f) Assert.LessOrEqual(box.x, chord, "fits the width of the slice");
        }

        [Test]
        public void TheFontFollowsTheRingButNeverShrinksBelowReadable()
        {
            RadialMenu.Scale = .6f; Assert.GreaterOrEqual(RadialMenu.FontSize, 13f);
            RadialMenu.Scale = 1f; Assert.AreEqual(14f, RadialMenu.FontSize);
            RadialMenu.Scale = 1.5f; Assert.Greater(RadialMenu.FontSize, 14f);
        }

        private static List<RadialItem> Ring(params string[] labels) { var list = new List<RadialItem>(); foreach (var l in labels) list.Add(new RadialItem(l, () => { })); return list; }

        [TestCase(.6f)] [TestCase(1f)] [TestCase(1.5f)]
        public void EveryWordOfTheRealMenusFitsWholeAtEverySize(float scale)
        {
            RadialMenu.Scale = scale;
            var menus = new[]
            {
                Ring("Ir até aqui", "Sentar aqui", "Voar", "Teleportar para cá", "Editar terreno", "Sobre este terreno", "Gerenciar terrenos", "Copiar local", "Marcar localização", "Informações da região", "Criar objeto aqui"),
                Ring("Ver perfil", "Enviar mensagem", "Oferecer teletransporte", "Pedir para ir até", "Remover silêncio", "Parar de seguir", "Convidar para grupo…", "Mais…"),
                Ring("Pegar", "Pegar cópia", "Criar cópia", "Editar conjunto", "Excluir", "Tocar", "Sentar aqui", "Mais…"),
            };
            foreach (var items in menus)
            {
                var pages = RadialMenu.Paged(items, out var fit); var count = 1; foreach (var p in pages) count = Mathf.Max(count, p.Count);
                Assert.IsTrue(RadialMenu.Fits(items, count, fit), "the words fit their slices: " + items[0].Label + " at " + scale);
                Assert.LessOrEqual(fit, RadialMenu.MaxFit);
            }
        }

        [Test]
        public void ElevenActionsGoInPagesOfEightWhenTheirWordsDoNotFitTwelveSlices()
        {
            var ground = Ring("Ir até aqui", "Sentar aqui", "Voar", "Teleportar para cá", "Editar terreno", "Sobre este terreno", "Gerenciar terrenos", "Copiar local", "Marcar localização", "Informações da região", "Criar objeto aqui");
            var pages = RadialMenu.Paged(ground, out _);
            Assert.Greater(pages.Count, 1); Assert.LessOrEqual(pages[0].Count, 8);
            Assert.That(pages[0].ConvertAll(i => i.Label), Has.Member("Copiar local").And.Member("Gerenciar terrenos"));   // the first page keeps what the world check looks for
        }

        [Test]
        public void LongWordsMakeTheRingBiggerAndShortOnesLeaveItAlone()
        {
            var shortOnes = new List<RadialItem>(); for (var i = 0; i < 8; i++) shortOnes.Add(new RadialItem("Tocar", () => { }));
            Assert.AreEqual(1f, RadialMenu.FitFor(shortOnes));
            var longOnes = new List<RadialItem>(shortOnes) { [0] = new RadialItem("Oferecer teletransporte para esta pessoa agora", () => { }) };
            var fit = RadialMenu.FitFor(longOnes); Assert.Greater(fit, 1f); Assert.LessOrEqual(fit, RadialMenu.MaxFit);
        }
    }
}
