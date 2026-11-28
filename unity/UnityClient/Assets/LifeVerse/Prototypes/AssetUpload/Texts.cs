using System.Collections.Generic;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>The Portuguese words of the components ("window:name" wins over "name"). Prices and weights are examples: the owner has not approved any.</summary>
    public static class Texts
    {
        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            // ---- common to the small windows ----
            ["name_label"] = "Nome:", ["description_label"] = "Descrição:", ["cancel_btn"] = "Cancelar", ["ok_btn"] = "Enviar (VC$ 10)", ["info_text"] = "Valores de exemplo. O preço vem do servidor.",
            // ---- model ----
            ["model:name_label"] = "Nome do modelo:", ["model:cancel_btn"] = "Cancelar", ["model:ok_btn"] = "Enviar", ["calculate_btn"] = "Calcular peso e preço", ["reset_btn"] = "Limpar ajustes e formulário",
            ["source"] = "Origem", ["triangles"] = "Triângulos", ["vertices"] = "Vértices",
            ["high_label"] = "Alto", ["medium_label"] = "Médio", ["low_label"] = "Baixo", ["lowest_label"] = "Mínimo",
            ["lod_browse_high"] = "Procurar…", ["lod_browse_medium"] = "Procurar…", ["lod_browse_low"] = "Procurar…", ["lod_browse_lowest"] = "Procurar…",
            ["gen_normals"] = "Gerar normais", ["crease_label"] = "Ângulo:",
            ["first_step_name"] = "Passo 1: modelo físico", ["physics_browse"] = "Procurar…", ["method_label"] = "Passo 2: dividir em cascos (opcional)",
            ["analysis_method_label"] = "Método:", ["quality_label"] = "Qualidade:", ["smooth_method_label"] = "Suavizar:", ["Close Holes (Slow)"] = "Fechar buracos", ["Decompose"] = "Analisar", ["decompose_cancel"] = "Cancelar",
            ["second_step_label"] = "Passo 3: simplificar", ["simp_method_header"] = "Método:", ["pass_method_header"] = "Passes:", ["Detail Scale label"] = "Detalhe:", ["Retain%_label"] = "Manter:", ["Simplify"] = "Simplificar", ["simplify_cancel"] = "Cancelar",
            ["results_text"] = "Total:", ["scale_label"] = "Escala (1 = original):", ["dimensions_label"] = "Medidas:", ["upload_textures"] = "Incluir texturas",
            ["upload_skin"] = "Incluir pesos de pele", ["upload_joints"] = "Incluir posições de juntas", ["lock_scale_if_joint_position"] = "Travar escala se houver posição de junta", ["pelvis_offset_label"] = "Altura do avatar (Z):",
            ["skin_too_many_joints"] = "Juntas demais", ["skin_unknown_joint"] = "Junta desconhecida", ["joints_descr"] = "Juntas:", ["verbose_logging"] = "Registro detalhado (lento)",
            ["warning_title"] = "AVISO:", ["warning_message"] = "Você não tem direito de enviar modelos.", ["lod_label"] = "Visualização:", ["label_display"] = "Mostrar:",
            ["show_edges"] = "Arestas", ["show_physics"] = "Física", ["show_textures"] = "Texturas", ["show_skin_weight"] = "Pesos de pele", ["show_joint_overrides"] = "Juntas trocadas", ["show_joint_positions"] = "Juntas", ["physics_explode_label"] = "Afastar cascos:",
            ["upload_fee"] = "Preço: VC$ —", ["prim_weight"] = "Impacto: —", ["download_weight"] = "Download: —", ["physics_weight"] = "Física: —", ["server_weight"] = "Servidor: —",
            ["model:price_breakdown_panel/text"] = "Preço por parte", ["price_breakdown_labels"] = "Download:\nFísica:\nInstâncias:\nTexturas:\nModelo:", ["price_breakdown"] = "—\n—\n—\n—\n—",
            ["model:physics_costs_panel/text"] = "Custo físico", ["physics_breakdown_labels"] = "Casco base:\nMalha:\nAnalisada:", ["physics_breakdown"] = "—\n—\n—",
            // ---- animation ----
            ["priority"] = "Prioridade", ["loop_check"] = "Repetir", ["loop_in_point"] = "Início %", ["loop_out_point"] = "Fim %", ["hand_label"] = "Pose das mãos", ["emote_label"] = "Expressão", ["preview_label"] = "Ver enquanto", ["ease_in_time"] = "Entrada suave (s)", ["ease_out_time"] = "Saída suave (s)",
            ["bad_animation_text"] = "Não foi possível ler a animação.",
            // ---- image ----
            ["image:preview_label"] = "Ver como:", ["lossless_check"] = "Compressão sem perdas", ["bad_image_text"] = "Não foi possível ler a imagem.",
            // ---- bulk ----
            ["number_of_items"] = "Arquivos a enviar: 6", ["textures_2k_warning"] = "Texturas grandes serão reduzidas a no máximo 2048 pixels.", ["upload_2k"] = "Reduzir texturas a no máximo 1024 px", ["upload_cost"] = "Preço total: VC$ 90 (exemplo)", ["upload_btn"] = "Enviar",
            ["new_folder_textbox"] = "Como as texturas são reduzidas no envio",
            // ---- material ----
            ["double sided"] = "Dois lados", ["base_color_lbl"] = "Cor base:", ["base_color_tint_lbl"] = "Tom", ["base_color_transparency_lbl"] = "Opacidade", ["alpha_mode_lbl"] = "Transparência", ["alpha_cutoff_lbl"] = "Corte",
            ["metallic_roughness_lbl"] = "Metal e aspereza:", ["metallic_factor_lbl"] = "Metal", ["roughness_factor_lbl"] = "Aspereza", ["emissive_lbl"] = "Emissiva:", ["emissive_tint_lbl"] = "Tom", ["normal_lbl"] = "Normal:",
            ["base_color_upload_fee"] = "VC$ 10 (exemplo)", ["metallic_upload_fee"] = "VC$ 10 (exemplo)", ["emissive_upload_fee"] = "Sem preço de envio", ["normal_upload_fee"] = "VC$ 10 (exemplo)",
            ["unsaved_changes"] = "Mudanças não salvas", ["save"] = "Salvar", ["save_as"] = "Salvar como…", ["total_upload_fee"] = "Preço total: VC$ 30 (exemplo)", ["material:cancel"] = "Cancelar",
        };

        /// <summary>The choices of the lists, translated.</summary>
        private static readonly Dictionary<string, string> Choices = new Dictionary<string, string>
        {
            ["Load from file"] = "Carregar arquivo", ["Generate Auto"] = "Gerar automático", ["Generate Precise"] = "Gerar preciso", ["Generate Sloppy"] = "Gerar solto", ["Use LoD above"] = "Usar o de cima",
            ["Triangle Limit"] = "Máx. triângulos", ["Error Threshold"] = "Erro máximo", ["High"] = "Alto", ["Medium"] = "Médio", ["Low"] = "Baixo", ["Lowest"] = "Mínimo",
            ["Spread"] = "Abertas", ["(None)"] = "(nenhuma)", ["Standing"] = "Parado", ["Image"] = "Imagem", ["Opaque"] = "Opaca",
        };

        public static string Of(Widget w)
        {
            if (w.Id.EndsWith("price_breakdown_panel/text", System.StringComparison.Ordinal)) return Words["model:price_breakdown_panel/text"];
            if (w.Id.EndsWith("physics_costs_panel/text", System.StringComparison.Ordinal)) return Words["model:physics_costs_panel/text"];
            // the analysis panel repeats the names of its headings with other words
            if (w.Id.Contains("physics analysis havok")) { if (w.Name == "quality_label") return "Qualidade:"; }
            return Words.TryGetValue(w.Window + ":" + w.Name, out var own) ? own : Words.TryGetValue(w.Name, out var any) ? any : null;
        }

        /// <summary>The original word of the list for what a state shows in Portuguese (the first of the list when none matches).</summary>
        public static string Original(Widget w, string shown) { foreach (var item in w.Items) if (Choices.TryGetValue(item, out var words) && words == shown) return item; return w.Items.Length > 0 ? w.Items[0] : ""; }

        public static string Choice(Widget w)
        {
            var first = w.Items.Length > 0 ? w.Items[0] : "";
            return Choices.TryGetValue(first, out var words) ? words : first;
        }
    }
}
