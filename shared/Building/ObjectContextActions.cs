using LifeVerse.Shared.Items;

namespace LifeVerse.Shared.Building;

/// <summary>What the menu of the right button can offer for an object of the world.</summary>
public enum ObjectAction
{
    Touch, Sit, Open, Buy, Pay, Take, TakeCopy, Duplicate, Edit, EditPart, EditLinkset, Rename, Delete, Protect, Unprotect, ReturnToOwner, Properties, Inspect, Scripts, Zoom, Hold, RebuildCollision, AttachHud, AttachBody,
}

/// <summary>
/// What the person's client knows about an object when the right button is pressed on it. <see cref="OwnerRights"/> are the rights of the whole linkset (the strictest of its parts),
/// as the server judges them; <see cref="HeldBy"/> is the name of somebody else editing it right now; <see cref="ManagesLand"/> is true when the person owns the island or the land
/// under the object (the island decides again in every case); <see cref="ExactModel"/> is true for an imported model that collides with its own surface ("Malha do nível alto").
/// </summary>
public sealed record ObjectFacts(
    Guid Me, Guid Owner, int OwnerRights, bool EditLocked = false, bool AnyoneCopy = false, string SaleType = "none", long SalePrice = 0, long PayPrice = 0,
    int Carried = 0, int LinksetSize = 1, string? HeldBy = null, bool ManagesLand = false, bool CanBuild = true, bool Physical = false, bool ExactModel = false);

/// <summary>One line of the menu: shown, perhaps greyed out with the reason, and how early it comes (the first ones fill the quick ring).</summary>
public sealed record ObjectChoice(ObjectAction Action, string Label, bool Enabled, string Hint, int Order);

/// <summary>
/// The menu of the right button for an object, decided from who the person is to the object and what its rights allow (in the spirit of the Second Life viewer: the owner may take,
/// take a copy, duplicate, edit, delete; somebody else may touch, sit, buy, pay, and copy only what is marked "qualquer um pode copiar"). An action that does not fit the object is
/// not shown; one that fits but cannot be done now (protected, being edited by somebody else, cannot be copied…) is shown greyed out with the reason. The island checks everything
/// again: this only keeps the menu honest.
/// </summary>
public static class ObjectContextActions
{
    /// <summary>The words of each action (Portuguese). Replacing this table translates the menu.</summary>
    public static readonly IReadOnlyDictionary<ObjectAction, string> Labels = new Dictionary<ObjectAction, string>
    {
        [ObjectAction.Touch] = "Tocar", [ObjectAction.Sit] = "Sentar aqui", [ObjectAction.Open] = "Abrir", [ObjectAction.Buy] = "Comprar", [ObjectAction.Pay] = "Pagar",
        [ObjectAction.Take] = "Pegar", [ObjectAction.TakeCopy] = "Pegar cópia", [ObjectAction.Duplicate] = "Criar cópia", [ObjectAction.Edit] = "Editar",
        [ObjectAction.EditPart] = "Editar peça", [ObjectAction.EditLinkset] = "Editar conjunto", [ObjectAction.Rename] = "Renomear", [ObjectAction.Delete] = "Excluir",
        [ObjectAction.Protect] = "Bloquear", [ObjectAction.Unprotect] = "Desbloquear", [ObjectAction.ReturnToOwner] = "Devolver ao dono", [ObjectAction.Properties] = "Propriedades",
        [ObjectAction.Inspect] = "Inspecionar", [ObjectAction.Scripts] = "Scripts", [ObjectAction.Zoom] = "Dar zoom", [ObjectAction.Hold] = "Segurar", [ObjectAction.RebuildCollision] = "Refazer colisão",
        [ObjectAction.AttachHud] = "Anexar à HUD", [ObjectAction.AttachBody] = "Anexar ao avatar",
    };

    /// <summary>How many actions the quick ring shows before "Mais…" (the ring holds eight slices; the eighth is "Mais…").</summary>
    public const int QuickCount = 7;

    public static IReadOnlyList<ObjectChoice> For(ObjectFacts f)
    {
        var list = new List<ObjectChoice>();
        var mine = f.Me != Guid.Empty && f.Owner == f.Me; var manager = mine || f.ManagesLand;
        var copy = ItemRights.Has(f.OwnerRights, Right.Copy); var modify = ItemRights.Has(f.OwnerRights, Right.Modify); var transfer = ItemRights.Has(f.OwnerRights, Right.Transfer);
        var busy = !string.IsNullOrEmpty(f.HeldBy); var busyWhy = f.HeldBy + " está editando este objeto agora.";
        const string protectedWhy = "Está bloqueado contra edição: desbloqueie primeiro.";
        void Add(ObjectAction action, int order, bool enabled = true, string hint = "", string? label = null) => list.Add(new ObjectChoice(action, label ?? Labels[action], enabled, hint, order));

        if (mine)
        {
            Add(ObjectAction.Take, 0, !f.EditLocked && !busy, f.EditLocked ? protectedWhy : busy ? busyWhy : f.LinksetSize > 1 ? $"Guarda o conjunto inteiro ({f.LinksetSize} peças) no inventário e tira do mundo." : "Guarda no inventário e tira do mundo.");
            Add(ObjectAction.TakeCopy, 1, copy, copy ? "Guarda uma cópia no inventário; o original fica onde está." : "Este objeto não pode ser copiado.");
            var takeWhy = f.EditLocked ? protectedWhy : busy ? busyWhy : null;
            Add(ObjectAction.AttachBody, 9, takeWhy == null, takeWhy ?? "Pega para o inventário e prende no corpo (mão direita; muda de ponto em Anexos do corpo).");
            Add(ObjectAction.AttachHud, 9, takeWhy == null, takeWhy ?? "Pega para o inventário e põe na sua tela, num ponto da HUD; só você vê. Os scripts dele continuam funcionando.");
            Add(ObjectAction.Duplicate, 2, copy && f.CanBuild && !busy, !copy ? "Este objeto não pode ser copiado." : !f.CanBuild ? "Você não pode construir aqui." : busy ? busyWhy : "Uma cópia ao lado do original.");
        }
        else if (f.AnyoneCopy)
            Add(ObjectAction.TakeCopy, 2, copy && transfer, !copy ? "Este objeto não pode ser copiado." : !transfer ? "O dono não pode passar este objeto adiante." : "O dono deixa qualquer pessoa guardar uma cópia; o original fica onde está.");

        Add(ObjectAction.Touch, mine ? 5 : 0); Add(ObjectAction.Sit, mine ? 6 : 1);
        if (f.SaleType != "none" && !mine) Add(ObjectAction.Buy, 0, true, (f.SalePrice == 0 ? "O dono pôs à venda por VC$ 0 (é uma venda dele, com recibo). " : "") + f.SaleType switch { "copy" => "Você recebe uma cópia.", "contents" => "Você recebe o que ele carrega.", _ => "O objeto passa a ser seu." }, f.SalePrice == 0 ? "Pegar grátis" : $"Comprar por VC$ {f.SalePrice:N0}");   // still the owner's sale, with its receipt: never a transfer nobody decided
        if (f.PayPrice > 0 && !mine) Add(ObjectAction.Pay, 1, true, "Paga ao dono do objeto.", $"Pagar VC$ {f.PayPrice:N0}");
        if (f.Physical && manager) Add(ObjectAction.Hold, mine ? 5 : 2, !f.EditLocked, f.EditLocked ? protectedWhy : "Pega com a mão e carrega até onde você olha. Botão esquerdo arremessa; G ou Esc solta. Só objetos que obedecem à física e pesam até 100 kg.");
        if (f.Carried > 0) Add(ObjectAction.Open, 3, true, $"Ver o que ele carrega ({f.Carried} itens).", $"Abrir ({f.Carried})");

        if (manager)
        {
            var editWhy = f.EditLocked ? protectedWhy : busy ? busyWhy : modify ? "Mover, girar, mudar tamanho, cor e conteúdo." : "Não pode ser modificado: só mover e girar.";
            if (f.LinksetSize > 1) { Add(ObjectAction.EditLinkset, 3, !f.EditLocked && !busy, editWhy); Add(ObjectAction.EditPart, 9, !f.EditLocked && !busy && modify, modify ? "Só esta peça do conjunto." : "Não pode ser modificado."); }
            else Add(ObjectAction.Edit, 3, !f.EditLocked && !busy, editWhy);
            Add(ObjectAction.Delete, 4, !f.EditLocked && !busy, f.EditLocked ? protectedWhy : busy ? busyWhy : "Apaga do mundo (Ctrl+Z desfaz).");
            if (mine) Add(ObjectAction.Rename, 10, modify && !f.EditLocked, !modify ? "Não pode ser modificado." : f.EditLocked ? protectedWhy : "");
            Add(f.EditLocked ? ObjectAction.Unprotect : ObjectAction.Protect, 11, true, f.EditLocked ? "Volta a poder ser movido, mudado e apagado." : "Protege contra edição sem querer.");
            if (!mine) Add(ObjectAction.ReturnToOwner, 8, true, "Manda o objeto de volta para o inventário do dono.");
            Add(ObjectAction.Scripts, 13);
            if (mine && f.ExactModel) Add(ObjectAction.RebuildCollision, 15, !f.EditLocked && !busy, f.EditLocked ? protectedWhy : busy ? busyWhy : "Calcula de novo a forma por onde se anda e se bate neste modelo (paredes, chão, portas), com a versão atual do jogo. Vale para todas as cópias dele.");
        }

        Add(ObjectAction.Inspect, mine ? 7 : 4, true, "Criador, dono e permissões (copiar, modificar, transferir).");
        Add(ObjectAction.Properties, 12, true, mine ? "Nome, descrição, permissões, venda e ação do clique." : "O que o dono mostra deste objeto.");
        Add(ObjectAction.Zoom, 14);
        return list.OrderBy(c => c.Order).ThenBy(c => c.Action).ToList();
    }

    /// <summary>The actions of the quick ring: the first ones that can be used now (greyed ones only stay in the full menu).</summary>
    public static IReadOnlyList<ObjectChoice> Quick(IReadOnlyList<ObjectChoice> all) => all.Where(c => c.Enabled).Take(QuickCount).ToList();

    /// <summary>The rights of a linkset as the server judges them: only what every part allows.</summary>
    public static int LinksetRights(IEnumerable<int> parts) { var all = ItemRights.All; foreach (var p in parts) all &= ItemRights.Normalize(p); return all; }
}
