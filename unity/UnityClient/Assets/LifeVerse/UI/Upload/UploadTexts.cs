using System.Collections.Generic;

namespace LifeVerse.Unity.UI
{
    /// <summary>The Portuguese words of the components of the model upload window, by their original names (the texts the owner approved with the prototype).</summary>
    public static class UploadTexts
    {
        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            ["name_label"] = "Nome do modelo:", ["cancel_btn"] = "Cancelar", ["ok_btn"] = "Enviar", ["calculate_btn"] = "Calcular peso e preço", ["reset_btn"] = "Limpar ajustes e formulário",
            ["source"] = "Origem", ["triangles"] = "Triângulos", ["vertices"] = "Vértices",
            ["high_label"] = "Alto", ["medium_label"] = "Médio", ["low_label"] = "Baixo", ["lowest_label"] = "Mínimo",
            ["lod_browse_high"] = "Procurar…", ["lod_browse_medium"] = "Procurar…", ["lod_browse_low"] = "Procurar…", ["lod_browse_lowest"] = "Procurar…",
            ["gen_normals"] = "Gerar normais", ["crease_label"] = "Ângulo:",
            ["first_step_name"] = "Passo 1: modelo físico", ["physics_browse"] = "Procurar…", ["method_label"] = "Passo 2: dividir em cascos (opcional)",
            ["analysis_method_label"] = "Método:", ["quality_label"] = "Qualidade:", ["smooth_method_label"] = "Suavizar:", ["Decompose"] = "Analisar",
            ["second_step_label"] = "Passo 3: simplificar", ["simp_method_header"] = "Método:", ["pass_method_header"] = "Passes:", ["Detail Scale label"] = "Detalhe:", ["Simplify"] = "Simplificar",
            ["results_text"] = "Total:", ["scale_label"] = "Escala (1 = original):", ["dimensions_label"] = "Medidas:", ["upload_textures"] = "Incluir texturas",
            ["upload_skin"] = "Incluir pesos de pele", ["upload_joints"] = "Incluir posições de juntas", ["lock_scale_if_joint_position"] = "Travar escala se houver posição de junta", ["pelvis_offset_label"] = "Altura do avatar (Z):",
            ["joints_descr"] = "Juntas:", ["verbose_logging"] = "Registro detalhado", ["warning_title"] = "AVISO:", ["lod_label"] = "Visualização:", ["label_display"] = "Mostrar:",
            ["show_edges"] = "Arestas", ["show_physics"] = "Física", ["show_textures"] = "Texturas", ["show_skin_weight"] = "Pesos de pele", ["show_joint_overrides"] = "Juntas trocadas", ["show_joint_positions"] = "Juntas", ["physics_explode_label"] = "Afastar cascos:",
            ["price_breakdown_labels"] = "Modelo:\nTriângulos:\nTexturas:\nCascos:\nTotal:", ["physics_breakdown_labels"] = "Colisor:\nMalha:\nAnalisada:",
            ["text"] = "Preço por parte", ["text#2"] = "Custo físico",
        };

        public static string Of(string name) => Words.TryGetValue(name, out var words) ? words : "";
    }
}
