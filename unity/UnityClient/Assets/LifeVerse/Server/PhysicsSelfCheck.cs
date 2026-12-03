using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.IslandServer.Core;
using LifeVerse.IslandServer.Scripts;
using LifeVerse.Scripting;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Terrain;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Server
{
    /// <summary>
    /// Checks the island physics on the real PhysX. Runs in the player with -lifeverse-physics-selfcheck (prints "event=physics_self_check result=passed|failed" and quits)
    /// and in the edit-mode tests. Everything it asserts is an observable consequence: a ball falls to the ground and sleeps, lands on a fixed box, is kicked by a walker,
    /// takes an impulse from a script, bounces with the right energy, and the ground follows the sculpted terrain.
    /// </summary>
    public static class PhysicsSelfCheck
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Contains("-lifeverse-physics-selfcheck")) return;
            string failure = null; int checks = 0;
            try { checks = Run(); } catch (Exception exception) { failure = exception.Message + " " + exception.StackTrace; }
            Console.WriteLine(failure == null ? $"event=physics_self_check result=passed checks={checks}" : $"event=physics_self_check result=failed error={failure}");
            CheckRun.Quit(failure == null ? 0 : 1);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootReport()
        {
            if (!Environment.GetCommandLineArgs().Contains("-lifeverse-physics-report")) return;
            try { foreach (var line in PhysicsComparisonReport.Report()) Console.WriteLine(line); Console.WriteLine("UNITY_DONE"); CheckRun.Quit(0); }
            catch (Exception exception) { Console.WriteLine("UNITY_FAILED " + exception.Message); CheckRun.Quit(1); }
        }

        private static string Json(string mode, float mass = 1f, float bounce = 0f) => $"{{\"mode\":\"{mode}\",\"mass\":{mass.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"bounce\":{bounce.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}";

        private static PhysicsBodyDefinition Def(Guid id, string type, float x, float y, float z, float scale, string physics, float sx = 0, float sy = 0, float sz = 0) =>
            new(id, type, new Vec3(x, y, z), new Vec3(0, 0, 0), new Vec3(sx == 0 ? scale : sx, sy == 0 ? scale : sy, sz == 0 ? scale : sz), physics, true);

        private static void Expect(bool condition, string what) { if (!condition) throw new InvalidOperationException(what); }

        private static void Run(UnityIslandPhysics physics, float seconds) { for (var i = 0; i < seconds * 60; i++) physics.Step(1f / 60f); }

        public static int Run()
        {
            var checks = 0; var terrain = new TerrainMap();
            using var physics = new UnityIslandPhysics();
            physics.SetTerrain(terrain); Expect(physics.HasGround, "o terreno virou chão"); checks++;
            var ground = terrain.SampleHeight(5, 5);

            // 1. uma bola (raio 0,5) cai, quica pouco, para e dorme sobre o chão
            var ball = Guid.NewGuid(); var contacts = new List<(Guid, Guid?, bool, float)>();
            physics.Contacted = (self, other, entered, speed) => contacts.Add((self, other, entered, speed));
            physics.Sync(new[] { Def(ball, "sphere", 5, ground + 4, 5, 1, Json("physical")) });
            Expect(physics.BodyCount == 1, "um corpo"); checks++;
            Run(physics, 6);
            var pose = physics.Poses().Single();
            Expect(Math.Abs(pose.Y - (ground + .5f)) < .06f, $"a bola deveria repousar a {ground + .5f}, está em {pose.Y}"); checks++;
            Expect(pose.Asleep, "a bola deveria dormir"); checks++;
            Expect(contacts.Any(c => c.Item1 == ball && c.Item2 == null && c.Item3 && c.Item4 > 3f), "contato com o chão com a velocidade da queda"); checks++;

            // 2. uma caixa fixa (1 m de lado) recebe uma bola caindo em cima
            var box = Guid.NewGuid(); var second = Guid.NewGuid(); var boxGround = terrain.SampleHeight(12, 12);
            physics.Sync(new[] { Def(box, "cube", 12, boxGround + .5f, 12, 1, "{}"), Def(second, "sphere", 12, boxGround + 5, 12, 1, Json("physical")) });
            Expect(physics.BodyCount == 1 && physics.FixedCount == 1, "um corpo e uma caixa fixa (a primeira bola saiu da lista)"); checks++;
            Run(physics, 6);
            var onTop = physics.Poses().Single();
            Expect(Math.Abs(onTop.Y - (boxGround + 1f + .5f)) < .08f, $"a bola deveria estar sobre a caixa (y {boxGround + 1.5f}), está em {onTop.Y}"); checks++;

            // 3. quem anda empurra: a bola é chutada para longe dos pés, e dorme de novo longe dali
            var kicked = Guid.NewGuid(); var spot = terrain.SampleHeight(20, 20);
            physics.Sync(new[] { Def(kicked, "sphere", 20, spot + .5f, 20, 1, Json("physical", 1f)) });
            Run(physics, 3);
            var before = physics.Poses().Single();
            for (var i = 0; i < 40; i++) { physics.Push(19.2f, spot, 20, 4f, 0f); physics.Step(1f / 60f); }
            Run(physics, 1);
            var after = physics.Poses().Single();
            Expect(after.X > before.X + .5f, $"a bola deveria andar para +X ({before.X} -> {after.X})"); checks++;

            // 4. um script dá um impulso: a velocidade muda; "gravity" muda o peso aparente; ação desconhecida é recusada
            physics.Apply(kicked, "velocity", new Vec3(0, 0, 0)); Run(physics, 4);
            Expect(physics.Apply(kicked, "impulse", new Vec3(0, 6, 0)), "impulso aceito"); checks++;
            var velocity = physics.VelocityOf(kicked); Expect(velocity is { } v && v.Y > 4f, $"o impulso deveria subir a bola ({velocity})"); checks++;
            Expect(!physics.Apply(kicked, "explodir", new Vec3(1, 1, 1)), "ação desconhecida recusada"); checks++;
            Expect(!physics.Apply(Guid.NewGuid(), "impulse", new Vec3(1, 1, 1)), "objeto que não é corpo recusado"); checks++;

            // 5. quicar: uma bola com bounce 1 volta a uma boa parte da altura (a de bounce 0 não volta)
            var bouncy = Guid.NewGuid(); var floor = terrain.SampleHeight(30, 30);
            physics.Sync(new[] { Def(bouncy, "sphere", 30, floor + 5, 30, 1, Json("physical", 1f, 1f)) });
            var peak = 0f; var landed = false;
            for (var i = 0; i < 60 * 6; i++) { physics.Step(1f / 60f); var y = physics.Poses().Single().Y; if (!landed && y < floor + .6f) landed = true; if (landed) peak = Math.Max(peak, y - floor); }
            Expect(peak > 1.5f, $"a bola elástica deveria quicar para cima (pico {peak})"); checks++;

            // 6. o terreno esculpido vira o novo chão
            var settle = Guid.NewGuid();
            terrain.Apply(TerrainTool.Raise, 40, 40, TerrainMap.MaxBrushRadius, 1f); terrain.Apply(TerrainTool.Raise, 40, 40, TerrainMap.MaxBrushRadius, 1f);
            physics.SetTerrain(terrain);
            var raised = terrain.SampleHeight(40, 40);
            physics.Sync(new[] { Def(settle, "sphere", 40, raised + 4, 40, 1, Json("physical")) });
            Run(physics, 6);
            Expect(Math.Abs(physics.Poses().Single().Y - (raised + .5f)) < .12f, $"a bola deveria repousar no chão novo ({raised + .5f}), está em {physics.Poses().Single().Y}"); checks++;

            // 8. um modelo importado cai e repousa pela forma que veio com ele, não por uma caixa do tamanho da escala
            string WithShape(string geometry) => Json("physical").TrimEnd('}') + ",\"geometry\":" + geometry + "}";
            var slab = Guid.NewGuid(); var cube = Guid.NewGuid();
            var slabGround = terrain.SampleHeight(50, 50); var cubeGround = terrain.SampleHeight(54, 50);
            physics.Sync(new[]
            {
                Def(slab, "mesh", 50, slabGround + 3, 50, 2, WithShape("{\"v\":1,\"parts\":[{\"t\":\"box\",\"c\":[0,0,0],\"h\":[0.5,0.1,0.5]}]}")),
                Def(cube, "mesh", 54, cubeGround + 3, 50, 2, WithShape("{\"v\":1,\"parts\":[{\"t\":\"hull\",\"p\":[[-0.25,-0.25,-0.25],[0.25,-0.25,-0.25],[-0.25,0.25,-0.25],[0.25,0.25,-0.25],[-0.25,-0.25,0.25],[0.25,-0.25,0.25],[-0.25,0.25,0.25],[0.25,0.25,0.25]]}]}")),
            });
            Run(physics, 5);
            var rested = physics.Poses().ToDictionary(x => x.Id);
            Expect(Math.Abs(rested[slab].Y - (slabGround + .2f)) < .08f, $"a laje (0,2 m de espessura) deveria repousar em {slabGround + .2f}, está em {rested[slab].Y}"); checks++;
            Expect(Math.Abs(rested[cube].Y - (cubeGround + .5f)) < .08f, $"o casco de caixa (0,5 m de lado, escala 2) deveria repousar em {cubeGround + .5f}, está em {rested[cube].Y}"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 9. estados e propriedades: cinemático não cai e sustenta o que cai nele; sem gravidade fica no ar; arrasto freia a queda; "não empurrável" ignora quem anda
            string Plus(string extra, string mode = "physical") => Json(mode).TrimEnd('}') + "," + extra + "}";
            var still = Guid.NewGuid(); var onIt = Guid.NewGuid(); var floating = Guid.NewGuid(); var heavyAir = Guid.NewGuid(); var plain = Guid.NewGuid(); var fixedPlace = Guid.NewGuid();
            var g9 = terrain.SampleHeight(70, 70);
            physics.Sync(new[]
            {
                Def(still, "cube", 70, g9 + 3, 70, 1, Plus("\"friction\":0.5", "kinematic")), Def(onIt, "sphere", 70, g9 + 6, 70, 1, Json("physical")),
                Def(floating, "sphere", 76, g9 + 6, 70, 1, Plus("\"gravity\":false")), Def(heavyAir, "sphere", 82, g9 + 6, 70, 1, Plus("\"drag\":30")), Def(plain, "sphere", 88, g9 + 6, 70, 1, Json("physical")),
            });
            Run(physics, 1.2f);
            var early = physics.Poses().ToDictionary(x => x.Id);
            Expect(Math.Abs(early[still].Y - (g9 + 3)) < .01f, $"o corpo cinemático deveria ficar onde foi posto ({g9 + 3}), está em {early[still].Y}"); checks++;
            Expect(Math.Abs(early[floating].Y - (g9 + 6)) < .02f, $"o corpo sem gravidade deveria ficar no ar, está em {early[floating].Y}"); checks++;
            Expect(early[heavyAir].Y > early[plain].Y + .5f, $"o arrasto deveria frear a queda (com arrasto {early[heavyAir].Y}, sem {early[plain].Y})"); checks++;
            Run(physics, 6);
            var late = physics.Poses().ToDictionary(x => x.Id);
            Expect(Math.Abs(late[still].Y - (g9 + 3)) < .01f, "o corpo cinemático continua parado"); checks++;
            Expect(Math.Abs(late[onIt].Y - (g9 + 3 + .5f + .5f)) < .1f, $"a bola deveria repousar sobre o corpo cinemático (y {g9 + 4}), está em {late[onIt].Y}"); checks++;
            physics.Sync(new[] { Def(fixedPlace, "sphere", 96, g9 + .5f, 70, 1, Plus("\"pushable\":false")), Def(plain, "sphere", 99, g9 + .5f, 70, 1, Json("physical")) });
            Run(physics, 2); var rest = physics.Poses().ToDictionary(x => x.Id);
            for (var i = 0; i < 40; i++) { physics.Push(95.2f, g9, 70, 4f, 0f); physics.Push(98.2f, g9, 70, 4f, 0f); physics.Step(1f / 60f); }
            Run(physics, 1); var pushed = physics.Poses().ToDictionary(x => x.Id);
            Expect(Math.Abs(pushed[fixedPlace].X - rest[fixedPlace].X) < .05f, "o corpo não empurrável fica onde está"); checks++;
            Expect(pushed[plain].X > rest[plain].X + .5f, "o corpo comum é empurrado"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 10. objetos ligados (mesmo grupo) são um corpo só: a raiz decide, a peça filha é sólida, anda junto e responde pelo corpo
            var set = Guid.NewGuid(); var rootId = Guid.NewGuid(); var armId = Guid.NewGuid(); var topper = Guid.NewGuid(); 
            // um trecho plano (o conjunto de 2,5 m e a bola em cima precisam dele para não tombar)
            float fx = 110, fz = 110, flattest = float.MaxValue;
            for (var tx = 60f; tx <= 150f; tx += 6f) for (var tz = 60f; tz <= 150f; tz += 6f)
            {
                float low = float.MaxValue, high = float.MinValue; for (var ax = -2f; ax <= 4f; ax += 1f) for (var az = -2f; az <= 2f; az += 1f) { var h = terrain.SampleHeight(tx + ax, tz + az); low = Math.Min(low, h); high = Math.Max(high, h); }
                if (high - low < flattest) { flattest = high - low; fx = tx; fz = tz; }
            }
            var g10 = terrain.SampleHeight(fx, fz);
            PhysicsBodyDefinition Linked(Guid id, float x, float y, Guid? parent) => new(id, "cube", new Vec3(x, y, fz), new Vec3(0, 0, 0), new Vec3(1, 1, 1), parent == null ? Json("physical") : "{}", true, set, parent);
            physics.Sync(new[] { Linked(rootId, fx, g10 + 3, null), Linked(armId, fx + 1.5f, g10 + 3, rootId), Def(topper, "sphere", fx + 1.5f, g10 + 8, fz, 1, Json("physical")) });
            Expect(physics.BodyCount == 2, $"o conjunto ligado é um corpo (mais a bola): {physics.BodyCount}"); checks++;
            Run(physics, 6);
            var linkedPoses = physics.Poses().ToDictionary(x => x.Id);
            // o chão do ilha não é plano: o conjunto pode repousar inclinado, então tudo é conferido em relação à pose da raiz
            var rootPose = linkedPoses[rootId]; var turned = new Quaternion(rootPose.QX, rootPose.QY, rootPose.QZ, rootPose.QW); var armAt = new Vector3(rootPose.X, rootPose.Y, rootPose.Z) + turned * new Vector3(1.5f, 0, 0);
            Expect(rootPose.Y < g10 + 1.2f && rootPose.Y > g10 - .6f, $"a raiz repousa perto do chão ({g10 + .5f}), está em {rootPose.Y}"); checks++;
            Expect((armAt - new Vector3(linkedPoses[armId].X, linkedPoses[armId].Y, linkedPoses[armId].Z)).magnitude < .02f, "a peça ligada fica onde estava em relação à raiz"); checks++;
            var up = new Vector3(linkedPoses[armId].X, linkedPoses[armId].Y, linkedPoses[armId].Z) + new Quaternion(linkedPoses[armId].QX, linkedPoses[armId].QY, linkedPoses[armId].QZ, linkedPoses[armId].QW) * Vector3.up * 1f;
            Expect((new Vector3(linkedPoses[topper].X, linkedPoses[topper].Y, linkedPoses[topper].Z) - up).magnitude < .35f, $"a bola repousa sobre a peça ligada (esperado perto de {up}), está em ({linkedPoses[topper].X}, {linkedPoses[topper].Y}, {linkedPoses[topper].Z})"); checks++;
            var beforePush = linkedPoses[armId].X; physics.Sync(new[] { Linked(rootId, fx, g10 + .5f, null), Linked(armId, fx + 1.5f, g10 + .5f, rootId) });
            Expect(physics.Apply(armId, "velocity", new Vec3(3, 0, 0)), "uma ordem para a peça ligada vale para o corpo"); checks++;
            Run(physics, .5f); var carried = physics.Poses().ToDictionary(x => x.Id);
            Expect(carried[rootId].X > fx + .5f && Math.Abs(carried[armId].X - carried[rootId].X - 1.5f) < .3f, "o conjunto anda inteiro"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 11. o repouso salvo: os ângulos do banco seguem a ordem da Unity, e reler o objeto onde o corpo parou não o acorda nem o põe de volta
            foreach (var (ax, ay, az) in new[] { (0f, 0f, 0f), (30f, 0f, 0f), (0f, 135f, 0f), (0f, 0f, -70f), (20f, 40f, 60f), (-80f, 170f, 10f) })
            {
                var native = Quaternion.Euler(ax, ay, az); var mine = PoseMath.FromEuler(ax, ay, az);
                Expect(Quaternion.Angle(native, new Quaternion(mine.X, mine.Y, mine.Z, mine.W)) < .05f, $"PoseMath.FromEuler({ax},{ay},{az}) segue Quaternion.Euler"); checks++;
                var (bx, by, bz) = PoseMath.ToEuler(native.x, native.y, native.z, native.w);
                Expect(Quaternion.Angle(native, Quaternion.Euler(bx, by, bz)) < .05f, $"ToEuler volta à mesma orientação: ({ax},{ay},{az}) -> ({bx},{by},{bz})"); checks++;
            }
            var resting = Guid.NewGuid(); var g11 = terrain.SampleHeight(8, 8);
            physics.Sync(new[] { Def(resting, "cube", 8, g11 + 3, 8, 1, Json("physical")) }); Run(physics, 6);
            var stopped = physics.Poses().Single(); Expect(stopped.Asleep, "a caixa dormiu"); checks++;
            var euler = PoseMath.ToEuler(stopped.QX, stopped.QY, stopped.QZ, stopped.QW);
            PhysicsBodyDefinition Kept() => new(resting, "cube", new Vec3(stopped.X, stopped.Y, stopped.Z), new Vec3(euler.X, euler.Y, euler.Z), new Vec3(1, 1, 1), Json("physical"), true);
            physics.Rested(stopped); physics.Sync(new[] { Kept() });
            var kept = physics.Poses().Single(); Expect(kept.Asleep && Math.Abs(kept.Y - stopped.Y) < 1e-4f, "o objeto lido onde o corpo parou não o acorda"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());
            physics.Sync(new[] { Def(resting, "cube", 8, g11 + 3, 8, 1, Json("physical")) }); Run(physics, 6); // outro corpo igual, sem avisar o repouso
            physics.Sync(new[] { Kept() }); Expect(!physics.Poses().Single().Asleep, "sem o aviso, ler o objeto em outro lugar conta como mudança do construtor: o corpo é posto lá e acordado"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 12. a mão: leva um corpo até onde se aponta (contra a gravidade), recusa o pesado, o cinemático e o que não existe, e soltar o deixa cair ou voar
            var hand = Guid.NewGuid(); var heavy = Guid.NewGuid(); var frozen = Guid.NewGuid(); var g12 = terrain.SampleHeight(20, 20);
            physics.Sync(new[] { Def(hand, "sphere", 20, g12 + .6f, 20, 1, Json("physical", 5f)), Def(heavy, "cube", 30, g12 + 1, 30, 1, Json("physical", 500f)), Def(frozen, "cube", 40, g12 + 1, 40, 1, Json("kinematic")) });
            Expect(physics.Hold(hand, new Vec3(20, g12 + 4, 20), GrabRules.MaxMass), "a mão pega uma bola de 5 kg"); checks++;
            Expect(!physics.Hold(heavy, new Vec3(30, g12 + 4, 30), GrabRules.MaxMass) && !physics.Hold(frozen, new Vec3(40, g12 + 4, 40), GrabRules.MaxMass) && !physics.Hold(Guid.NewGuid(), new Vec3(0, 0, 0), GrabRules.MaxMass), "não pega o pesado, o cinemático nem o que não existe"); checks++;
            Run(physics, 2); var carried12 = physics.Poses().ToDictionary(x => x.Id)[hand];
            Expect(Math.Abs(carried12.Y - (g12 + 4)) < .35f && Math.Abs(carried12.X - 20) < .35f, $"a bola chega onde a mão aponta ({g12 + 4}) e fica, está em {carried12.Y}"); checks++;
            physics.Hold(hand, new Vec3(26, g12 + 4, 20), GrabRules.MaxMass); Run(physics, 2);
            Expect(Math.Abs(physics.Poses().ToDictionary(x => x.Id)[hand].X - 26) < .35f, "a mão leva a bola para o lado"); checks++;
            physics.Release(hand); Run(physics, 1);
            Expect(physics.Poses().ToDictionary(x => x.Id)[hand].Y < g12 + 3f, "solta, a bola cai"); checks++;
            physics.Sync(new[] { Def(hand, "sphere", 20, g12 + 3, 20, 1, Json("physical", 5f)) });
            physics.Hold(hand, new Vec3(20, g12 + 3, 20), GrabRules.MaxMass); Run(physics, 1); physics.Release(hand); physics.Apply(hand, "velocity", new Vec3(10, 3, 0)); var before12 = physics.Poses().Single().X; Run(physics, .5f);
            Expect(physics.Poses().Single().X > before12 + 2f, "arremessada, a bola voa para onde foi lançada"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 13. desempenho: cem corpos caem e assentam dentro do orçamento; longe de todo mundo o corpo congela onde está e volta quando alguém chega perto
            var crowd = new List<PhysicsBodyDefinition>(); var g13 = terrain.SampleHeight(10, 10);
            for (var i = 0; i < 100; i++) crowd.Add(Def(Guid.NewGuid(), i % 3 == 0 ? "sphere" : i % 3 == 1 ? "cylinder" : "cube", 8 + i % 10 * 1.4f, g13 + 1 + i / 10 * 1.3f, 8 + i / 10 * 1.4f, 1, Json("physical", 2f)));
            physics.Sync(crowd); Expect(physics.BodyCount == 100, "cem corpos"); checks++;
            var clock = System.Diagnostics.Stopwatch.StartNew(); Run(physics, 5); var perStep = clock.Elapsed.TotalMilliseconds / 300.0;
            Debug.Log($"[physics] cem corpos: {perStep:0.00} ms por passo (5 s de queda)");
            Expect(perStep < 8.0, $"cem corpos custam {perStep:0.00} ms por passo (limite 8)"); checks++;
            Run(physics, 15); Expect(physics.Poses().Count(p => p.Asleep) > 80, "a maioria dos cem corpos dorme depois de assentar (dormindo não custa)"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());
            var far = Guid.NewGuid(); var g13b = terrain.SampleHeight(30, 30);
            physics.Sync(new[] { Def(far, "sphere", 30, g13b + 20, 30, 1, Json("physical")) }); Run(physics, .3f);
            physics.Viewers(new[] { (1000f, 0f, 1000f) }); var held = physics.Poses().Single().Y; Run(physics, 2);
            Expect(physics.ActiveCount == 0 && Math.Abs(physics.Poses().Single().Y - held) < .001f, "ninguém por perto: o corpo para no ar onde estava e não conta como ativo"); checks++;
            physics.Viewers(new[] { (30f, g13b, 30f) }); Run(physics, 1);
            Expect(physics.ActiveCount == 1 && physics.Poses().Single().Y < held - 1f, "alguém chegou: o corpo volta a cair com a velocidade que tinha"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 14. os testes do pedido que o PhysX sozinho responde: caixa (1), objeto pesado (4), empilhamento (5), cadeira de várias peças que tomba inteira (3)
            var box14 = Guid.NewGuid();
            physics.Sync(new[] { Def(box14, "cube", fx, g10 + 3f, fz, 1, Json("physical", 5f)) }); Run(physics, 3);
            var rested14 = physics.Poses().Single(); Expect(rested14.Asleep && Math.Abs(rested14.Y - (g10 + .5f)) < .6f, $"teste 1: a caixa cai, bate no chão e para (y {rested14.Y}, dorme {rested14.Asleep})"); checks++;
            for (var i = 0; i < 40; i++) { physics.Push(fx - .9f, g10, fz, 4f, 0f); physics.Step(1f / 60f); }
            Run(physics, 1); Expect(physics.Poses().Single().X > fx + .3f, "teste 1: a caixa pode ser empurrada"); checks++;

            var light = Guid.NewGuid(); var cabinet = Guid.NewGuid();
            physics.Sync(new[] { Def(light, "cube", fx, g10 + .5f, fz - 2f, 1, Json("physical", 2f)), Def(cabinet, "cube", fx, g10 + .5f, fz + 2f, 1, Json("physical", 400f)) }); Run(physics, 2);
            var startLight = physics.Poses().ToDictionary(x => x.Id)[light].X; var startCabinet = physics.Poses().ToDictionary(x => x.Id)[cabinet].X;
            for (var i = 0; i < 40; i++) { physics.Push(fx - .9f, g10, fz - 2f, 4f, 0f); physics.Push(fx - .9f, g10, fz + 2f, 4f, 0f); physics.Step(1f / 60f); }
            Run(physics, 2); var pushed14 = physics.Poses().ToDictionary(x => x.Id);
            var movedLight = pushed14[light].X - startLight; var movedCabinet = pushed14[cabinet].X - startCabinet;
            Expect(movedLight > .5f && movedCabinet < movedLight / 3f, $"teste 4: o mesmo empurrão move o leve {movedLight:0.00} m e o armário de 400 kg só {movedCabinet:0.00} m"); checks++;

            var tower = new List<Guid>(); var towerDefs = new List<PhysicsBodyDefinition>();
            for (var i = 0; i < 5; i++) { var id = Guid.NewGuid(); tower.Add(id); towerDefs.Add(Def(id, "cube", fx, g10 + .5f + i * 1.02f, fz, 1, Json("physical", 2f))); }
            physics.Sync(towerDefs); Run(physics, 10); var stacked = physics.Poses().ToDictionary(x => x.Id);
            var tops = tower.Select(id => stacked[id]).OrderBy(p => p.Y).ToList();
            Expect(tops.All(p => p.Asleep), "teste 5: a pilha dorme (sem vibração)"); checks++;
            Expect(Math.Abs(tops[4].X - fx) < .3f && Math.Abs(tops[4].Z - fz) < .3f, "teste 5: a caixa de cima continua sobre a pilha"); checks++;
            Expect(Enumerable.Range(1, 4).All(i => tops[i].Y - tops[i - 1].Y > .9f && tops[i].Y - tops[i - 1].Y < 1.15f), "teste 5: nenhuma caixa atravessa a outra nem afunda"); checks++;

            var seat = Guid.NewGuid(); var back = Guid.NewGuid(); var chair = Guid.NewGuid();
            PhysicsBodyDefinition ChairPart(Guid id, float y, float z, float sy, float sz, Guid? parent) => new(id, "cube", new Vec3(fx, y, z), new Vec3(0, 0, 0), new Vec3(1, sy, sz), parent == null ? Json("physical", 8f) : "{}", true, chair, parent);
            physics.Sync(new[] { ChairPart(seat, g10 + .6f, fz, .2f, 1f, null), ChairPart(back, g10 + 1.45f, fz - .5f, 1.5f, .2f, seat) }); Run(physics, 2);
            var chairBefore = physics.Poses().ToDictionary(x => x.Id); var gap = (new Vector3(chairBefore[seat].X, chairBefore[seat].Y, chairBefore[seat].Z) - new Vector3(chairBefore[back].X, chairBefore[back].Y, chairBefore[back].Z)).magnitude;
            for (var i = 0; i < 30; i++) { physics.Apply(seat, "angular", new Vec3(-4f, 0, 0)); physics.Step(1f / 60f); }
            Run(physics, 2); var chairAfter = physics.Poses().ToDictionary(x => x.Id);
            var tilt = Quaternion.Angle(new Quaternion(chairBefore[seat].QX, chairBefore[seat].QY, chairBefore[seat].QZ, chairBefore[seat].QW), new Quaternion(chairAfter[seat].QX, chairAfter[seat].QY, chairAfter[seat].QZ, chairAfter[seat].QW));
            var gapAfter = (new Vector3(chairAfter[seat].X, chairAfter[seat].Y, chairAfter[seat].Z) - new Vector3(chairAfter[back].X, chairAfter[back].Y, chairAfter[back].Z)).magnitude;
            Expect(tilt > 30f, $"teste 3: a cadeira tomba ({tilt:0} graus)"); checks++;
            Expect(Math.Abs(gap - gapAfter) < .02f, $"teste 3: as peças não se separam (distância {gap:0.000} -> {gapAfter:0.000})"); checks++;
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 15. modelo oco e fixo (uma casa de 10 m que trouxe seus voxels): a bola solta lá dentro fica dentro, em cima do piso, e não em cima do telhado como ficaria num bloco
            {
                var room = new List<(System.Numerics.Vector3, System.Numerics.Vector3, System.Numerics.Vector3)>(); const float w = .45f;
                void Quad(System.Numerics.Vector3 a, System.Numerics.Vector3 b, System.Numerics.Vector3 c, System.Numerics.Vector3 d) { room.Add((a, b, c)); room.Add((a, c, d)); }
                System.Numerics.Vector3 P(float x, float y, float z) => new System.Numerics.Vector3(x, y, z);
                Quad(P(-w, -.5f, -w), P(w, -.5f, -w), P(w, -.5f, w), P(-w, -.5f, w)); Quad(P(-w, w, -w), P(w, w, -w), P(w, w, w), P(-w, w, w));
                Quad(P(w, -.5f, -w), P(w, w, -w), P(w, w, w), P(w, -.5f, w)); Quad(P(-w, -.5f, -w), P(-w, w, -w), P(-w, w, w), P(-w, -.5f, w));
                Quad(P(-w, -.5f, w), P(-w, w, w), P(w, w, w), P(w, -.5f, w)); Quad(P(-w, -.5f, -w), P(-w, w, -w), P(w, w, -w), P(w, -.5f, -w));
                var shell = CollisionVoxels.Of(room); Expect(shell != null, "a casa vira voxels");
                var house = Guid.NewGuid(); var inside = Guid.NewGuid(); var g15 = terrain.SampleHeight(fx, fz);
                var houseJson = new CollisionGeometry(new[] { CollisionPart.Box(System.Numerics.Vector3.Zero, new System.Numerics.Vector3(.5f)) }, shell).WriteInto("{\"collision\":true,\"shape\":\"triangle\"}");
                physics.Sync(new[] { Def(house, "mesh", fx, g15 + 5f, fz, 10, houseJson), Def(inside, "sphere", fx, g15 + 3f, fz, 1, Json("physical")) }); Run(physics, 4);
                var rest15 = physics.Poses().Single(p => p.Id == inside);
                Expect(rest15.Y < g15 + 5f, $"a bola fica dentro da casa oca (y {rest15.Y}, o telhado está em {g15 + 9.5f})"); checks++;
            }
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());

            // 7. um objeto removido da lista some da simulação
            physics.Sync(Array.Empty<PhysicsBodyDefinition>());
            Expect(physics.BodyCount == 0 && physics.FixedCount == 0, "tudo removido"); checks++;
            return checks;
        }
    }
}
