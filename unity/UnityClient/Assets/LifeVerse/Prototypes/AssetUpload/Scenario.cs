using System.Collections.Generic;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>What fills the preview area of a state. Every one is rendered or measured from a real file or mesh when the photo is taken.</summary>
    public enum Look { None, Bench, BenchEdges, BenchHulls, BenchHullsOnly, BodyRig, BenchTextured, BodyIdle, BodyWalk, Picture, PictureAlpha, Prim }

    /// <summary>One of the twenty-two states asked for, with example values. Nothing here is a decision about prices, limits or libraries.</summary>
    public sealed class Scenario
    {
        public int Number; public string Id, Title;
        /// <summary>The window of the coordinate map, or null for a window that only LifeVerse has.</summary>
        public string Window;
        public string Tab = "(janela)", Heading = "", Extension;
        public Look Look = Look.None;
        public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
        public readonly HashSet<string> Checked = new HashSet<string>(), Show = new HashSet<string>(), Hide = new HashSet<string>(), Off = new HashSet<string>(), On = new HashSet<string>();
        /// <summary>The components the comparison numbers, with why anything differs from the original.</summary>
        public (string Name, string Note)[] Compare = System.Array.Empty<(string, string)>();

        private Scenario Set(params (string Name, string Value)[] values) { foreach (var (name, value) in values) Values[name] = value; return this; }
        private Scenario Tick(params string[] names) { foreach (var n in names) Checked.Add(n); return this; }

        private static Scenario Model(int number, string id, string title, string tab, Look look)
        {
            var s = new Scenario { Number = number, Id = id, Title = title, Window = "model", Tab = tab, Look = look, Heading = "Importar modelo 3D" };
            s.Set(("description_form", "banco-do-deck"), ("preview_lod_combo", "Alto"));
            s.Checked.Add("show_textures");
            s.Hide.Add("lod_status_message_text"); s.Hide.Add("lod_status_message_icon");
            s.Off.Add("show_skin_weight"); s.Off.Add("show_joint_overrides"); s.Off.Add("show_joint_positions"); s.Off.Add("show_physics");
            s.Hide.Add("physics_explode"); s.Hide.Add("physics_explode_label"); s.Hide.Add("warning_title"); s.Hide.Add("warning_message"); s.Hide.Add("status");
            return s;
        }

        /// <summary>The rows of the level of detail tab; the counts of the preview mesh are written in when it is built.</summary>
        private Scenario Lods() => Set(("lod_source_high", "Carregar arquivo"), ("lod_file_high", "banco-do-deck.glb"), ("lod_source_medium", "Gerar automático"), ("lod_source_low", "Gerar automático"), ("lod_source_lowest", "Gerar automático"),
            ("lod_mode_medium", "Máx. triângulos"), ("lod_mode_low", "Máx. triângulos"), ("lod_mode_lowest", "Máx. triângulos"), ("crease_angle", "75"));

        private static List<Scenario> Build()
        {
            var all = new List<Scenario>();
            all.Add(new Scenario { Number = 1, Id = "menu", Title = "Menu de envio", Extension = "menu" });

            var lod = Model(2, "malha-lod", "Malha: nível de detalhe", "Level of Detail", Look.Bench).Lods();
            lod.Compare = new[] { ("description_form", "o campo é o nome do modelo, apesar do identificador"), ("import_tab", "mesmas cinco abas, em português"), ("lod_source_high", "mesmas origens; o nível alto só carrega ou gera"), ("lod_triangle_limit_medium", "valores reais da malha de exemplo"), ("gen_normals", ""), ("preview_panel", "malha real renderizada na Unity"), ("show_edges", ""), ("calculate_btn", "ocupa o lugar de Enviar até a cotação chegar"), ("upload_fee", "sem valor antes do cálculo") };
            all.Add(lod);

            var physics = Model(3, "malha-fisica", "Malha: física", "Physics", Look.BenchHulls).Set(("physics_lod_combo", "Baixo"), ("Method", "Superfície"), ("Decompose Quality", "Média"), ("Cosine%", "0 %"), ("Simplify Method", "Manter %"), ("Combine Quality", "1"), ("Detail Scale", "0,50"),
                ("physics_triangles", "Triângulos: {phys_tris}"), ("physics_points", "Vértices: {phys_verts}"), ("physics_hulls", "Cascos: {hulls}"));
            physics.Show.Add("physics_explode"); physics.Show.Add("physics_explode_label"); physics.Off.Remove("show_physics"); physics.Tick("show_physics"); physics.Hide.Add("physics_status_message_text"); physics.Hide.Add("physics_status_message_icon");
            physics.Compare = new[] { ("physics_lod_combo", "passo 1"), ("Method", "passo 2 como na compilação oficial (Havok), sem «Close Holes», que é da outra biblioteca; a do LifeVerse ainda não foi escolhida"), ("Decompose", ""), ("Simplify Method", "passo 3"), ("physics_triangles", "contagem das peças de exemplo"), ("show_physics", ""), ("physics_explode", "aparece com a física visível") };
            all.Add(physics);

            var options = Model(4, "malha-opcoes", "Malha: opções de envio", "Upload options", Look.BenchTextured).Set(("import_scale", "1,000"), ("import_dimensions", "{size}"));
            options.Tick("upload_textures");
            options.Compare = new[] { ("import_scale", "0,01 a 64"), ("import_dimensions", "medidas reais da malha, em metros"), ("upload_textures", ""), ("preview_panel", "") };
            all.Add(options);

            var rig = Model(5, "malha-rigging", "Malha: rigging e juntas", "Overrides", Look.BodyRig).Set(("description_form", "homem-lifeverse"), ("pelvis_offset", "0,00"), ("conflicts_description", "0 conflitos em {joints} juntas"), ("pos_overrides_descr", "Posições trocadas da junta «hips»:"));
            rig.Off.Remove("show_joint_positions"); rig.Off.Remove("show_skin_weight"); rig.Off.Remove("show_joint_overrides"); rig.Tick("upload_skin", "show_joint_positions"); rig.Checked.Remove("show_textures"); rig.Hide.Add("skin_too_many_joints"); rig.Hide.Add("skin_unknown_joint");
            rig.Compare = new[] { ("upload_skin", "liga só com esqueleto"), ("upload_joints", ""), ("lock_scale_if_joint_position", ""), ("pelvis_offset", "−3 a 3"), ("joints_list", "juntas lidas do corpo do jogo"), ("pos_overrides_list", ""), ("show_joint_positions", "esqueleto real sobre o corpo do jogo, mostrado como manequim") };
            all.Add(rig);

            var materials = Model(6, "malha-materiais", "Malha: materiais e texturas", "Upload options", Look.BenchTextured).Set(("import_scale", "1,000"), ("import_dimensions", "{size}"));
            materials.Tick("upload_textures"); materials.Extension = "materials";
            materials.Compare = new[] { ("upload_textures", "o original só tem esta opção; a lista de materiais é uma extensão ao lado"), ("show_textures", "") };
            all.Add(materials);

            var wire = Model(7, "malha-arestas", "Malha: arestas", "Level of Detail", Look.BenchEdges).Lods(); wire.Tick("show_edges");
            wire.Compare = new[] { ("show_edges", "arestas reais das faces voltadas para a câmera"), ("preview_panel", ""), ("preview_lod_combo", "") };
            all.Add(wire);

            var hulls = Model(8, "malha-colisores", "Malha: colisores", "Physics", Look.BenchHullsOnly).Set(("physics_lod_combo", "Baixo"), ("Method", "Superfície"), ("Decompose Quality", "Alta"), ("Cosine%", "0 %"), ("Simplify Method", "Manter %"), ("Combine Quality", "1"), ("Detail Scale", "0,50"),
                ("physics_triangles", "Triângulos: {phys_tris}"), ("physics_points", "Vértices: {phys_verts}"), ("physics_hulls", "Cascos: {hulls}"));
            hulls.Show.Add("physics_explode"); hulls.Show.Add("physics_explode_label"); hulls.Off.Remove("show_physics"); hulls.Tick("show_physics"); hulls.Hide.Add("physics_status_message_text"); hulls.Hide.Add("physics_status_message_icon");
            hulls.Compare = new[] { ("show_physics", ""), ("physics_explode", "cascos afastados do centro"), ("preview_panel", "os cascos são as peças do banco, não o resultado de uma decomposição"), ("physics_hulls", "") };
            all.Add(hulls);

            var cost = Model(9, "malha-custo", "Malha: peso e preço", "Level of Detail", Look.Bench).Lods().Set(("upload_fee", "Preço: VC$ 14"), ("prim_weight", "Impacto: 2,600"), ("download_weight", "Download: 1,840"), ("physics_weight", "Física: 2,600"), ("server_weight", "Servidor: 1,500"),
                ("price_breakdown", "3\n4\n0\n6\n1"), ("physics_breakdown", "0,360\n0,000\n2,240"), ("ok_btn", "Enviar"));
            cost.Show.Add("ok_btn"); cost.Hide.Add("calculate_btn");
            cost.Compare = new[] { ("ok_btn", "aparece no lugar de Calcular"), ("upload_fee", "valores de exemplo: a fórmula espera sua aprovação"), ("prim_weight", ""), ("price_breakdown", ""), ("physics_breakdown", "") };
            all.Add(cost);

            Scenario Anim(int number, string id, string title, Look look)
            {
                var s = new Scenario { Number = number, Id = id, Title = title, Window = "animation-bvh", Look = look, Heading = "acenar.bvh" };
                s.Set(("name_form", "acenar"), ("description_form", "aceno com a mão direita"), ("priority", "3"), ("loop_in_point", "0"), ("loop_out_point", "100"), ("hand_pose_combo", "Relaxadas"), ("emote_combo", "(nenhuma)"), ("preview_base_anim", "Parado"), ("ease_in_time", "0,30"), ("ease_out_time", "0,30"), ("playback_slider", "0.1"));
                s.Hide.Add("bad_animation_text"); return s;
            }
            var anim = Anim(10, "animacao", "Animação: importação", Look.BodyIdle);
            anim.Compare = new[] { ("name_form", ""), ("priority", "0 a 4"), ("hand_pose_combo", "13 poses"), ("emote_combo", "20 opções"), ("preview_base_anim", ""), ("ease_in_time", ""), ("play_btn", ""), ("mPreviewRect", "avatar do jogo com uma animação do jogo"), ("ok_btn", "preço de exemplo") };
            all.Add(anim);
            var loop = Anim(11, "animacao-repeticao", "Animação: repetição", Look.BodyIdle).Set(("loop_in_point", "20"), ("loop_out_point", "80"), ("playback_slider", "0.46"));
            loop.Tick("loop_check"); loop.Show.Add("pause_btn"); loop.Hide.Add("play_btn"); loop.Extension = "loop";
            loop.Compare = new[] { ("loop_check", "mexer nos pontos marca a caixa"), ("loop_in_point", ""), ("loop_out_point", ""), ("pause_btn", "troca de lugar com Reproduzir"), ("playback_slider", "o trecho repetido marcado na linha do tempo é extensão") };
            all.Add(loop);
            var walking = Anim(12, "animacao-avatar", "Animação: no avatar", Look.BodyWalk).Set(("preview_base_anim", "Andando"), ("playback_slider", "0.62"));
            walking.Show.Add("pause_btn"); walking.Hide.Add("play_btn");
            walking.Compare = new[] { ("mPreviewRect", "arrastar gira, a roda aproxima, como no original"), ("preview_base_anim", ""), ("stop_btn", "") };
            all.Add(walking);

            Scenario Picture(int number, string id, string title, Look look, string file)
            {
                var s = new Scenario { Number = number, Id = id, Title = title, Window = "image", Look = look, Heading = file + ".png" };
                s.Set(("name_form", file), ("description_form", ""), ("clothing_type_combo", "Imagem"), ("info_text", "256 × 256 · valores de exemplo")); s.Hide.Add("bad_image_text"); s.Off.Add("lossless_check"); return s;
            }
            var picture = Picture(13, "imagem", "Imagem: importação", Look.Picture, "azulejos");
            picture.Compare = new[] { ("name_form", ""), ("clothing_type_combo", "dez modos"), ("mPreviewRect", "a própria imagem"), ("lossless_check", "só imagens pequenas"), ("ok_btn", "preço de exemplo") };
            all.Add(picture);
            var alpha = Picture(14, "textura-transparencia", "Textura com transparência", Look.PictureAlpha, "selo-lifeverse"); alpha.Extension = "channels";
            alpha.Compare = new[] { ("mPreviewRect", "fundo quadriculado, como o original; canais são extensão ao lado") };
            all.Add(alpha);
            var prim = Picture(15, "textura-objeto", "Textura num objeto", Look.Prim, "madeira-clara").Set(("clothing_type_combo", "Prim esculpido")); prim.Extension = "shapes";
            prim.Compare = new[] { ("clothing_type_combo", "o prim esculpido não existe no LifeVerse: as formas ao lado são extensão"), ("mPreviewRect", "") };
            all.Add(prim);

            var sound = new Scenario { Number = 16, Id = "som", Title = "Som: importação", Window = "sound", Heading = "teclado.mp3", Extension = "sound" };
            sound.Set(("name_form", "teclado"), ("description_form", "som de digitação"));
            sound.Compare = new[] { ("name_form", ""), ("description_form", ""), ("ok_btn", "preço de exemplo; tocar, parar e a forma de onda são extensão abaixo; o MP3 também é extensão (o original só aceita WAV)"), ("cancel_btn", "") };
            all.Add(sound);

            var material = new Scenario { Number = 17, Id = "material", Title = "Material PBR", Window = "material", Heading = "Material: madeira do deck", Extension = "material3d" };
            material.Set(("transparency", "1,00"), ("alpha mode", "Opaca"), ("alpha cutoff", "0,50"), ("metalness factor", "0,00"), ("roughness factor", "0,65")); material.Off.Add("alpha cutoff"); material.On.Add("save"); material.On.Add("save_as");
            material.Compare = new[] { ("double sided", ""), ("base_color_texture", "textura do inventário"), ("alpha mode", ""), ("metalness factor", ""), ("roughness factor", ""), ("save", "liga com mudanças"), ("total_upload_fee", "preço de exemplo") };
            all.Add(material);

            all.Add(new Scenario { Number = 18, Id = "lote", Title = "Envio em lote: fila", Extension = "queue" });
            var confirm = new Scenario { Number = 19, Id = "confirmacao", Title = "Confirmação do preço", Window = "bulk", Heading = "Enviar em lote" };
            confirm.Compare = new[] { ("number_of_items", ""), ("textures_2k_warning", "aparece só com textura grande"), ("upload_2k", ""), ("upload_cost", "preço de exemplo"), ("upload_btn", ""), ("new_folder_textbox", "no original é um link para a wiki") };
            all.Add(confirm);
            all.Add(new Scenario { Number = 20, Id = "progresso", Title = "Envio em andamento", Extension = "progress" });
            all.Add(new Scenario { Number = 21, Id = "concluido", Title = "Envio concluído", Extension = "done" });
            all.Add(new Scenario { Number = 22, Id = "erro", Title = "Envio com erro", Extension = "error" });
            return all;
        }

        private static List<Scenario> _all;
        public static IReadOnlyList<Scenario> All => _all ??= Build();
    }
}
