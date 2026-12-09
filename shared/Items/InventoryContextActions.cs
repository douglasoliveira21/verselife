using LifeVerse.Shared.Items;

namespace LifeVerse.Shared.Items;

/// <summary>What the menu of the right button can offer for an item (or a folder) of the inventory.</summary>
public enum InventoryAction
{
    Open, Preview, Place, Edit, Wear, Replace, Attach, Detach, ApplyToObject, Play,
    Copy, Cut, Paste, Duplicate, Rename, MoveToFolder, Favorite, Unfavorite, Delete, Properties,
    NewSubfolder, Teleport, StopAnimations, AttachHud,
}

/// <summary>The groups the full menu is divided in (each one under a heading, so no line has to shrink).</summary>
public enum InventoryGroup { Use, Organize, Item }

/// <summary>
/// What the person's client knows about an inventory entry when the right button is pressed on it. <see cref="Attachable"/>: the item is a 3D model the body can wear;
/// <see cref="Attached"/>: it is worn now; <see cref="Clipboard"/>: something was copied or cut and can be pasted here (only into a folder, or next to an item in its folder).
/// </summary>
public sealed record InventoryFacts(
    string Category, int OwnerRights, bool IsFolder = false, bool Attachable = false, bool Attached = false, bool Favorite = false, bool InWorld = true,
    bool ObjectSelected = false, bool Clipboard = false, bool InBin = false, bool SystemFolder = false);

public sealed record InventoryChoice(InventoryAction Action, InventoryGroup Group, string Label, bool Enabled, string Hint);

/// <summary>
/// The menu of the right button in the inventory, by kind (in the spirit of the Second Life viewer): a construction is placed in the world or opened; something the body can wear is
/// worn, replaced or taken off; a picture is looked at or put on the chosen object; a sound or an animation is played in the preview; a script or a notecard is opened; a folder is
/// opened, gets a subfolder, is moved. Only what the item really can do is shown; copying is greyed out (with the reason) when the item cannot be copied. The platform checks again.
/// </summary>
public static class InventoryContextActions
{
    public static readonly IReadOnlyDictionary<InventoryAction, string> Labels = new Dictionary<InventoryAction, string>
    {
        [InventoryAction.Open] = "Abrir", [InventoryAction.Preview] = "Pré-visualizar", [InventoryAction.Place] = "Colocar no mundo", [InventoryAction.Edit] = "Editar",
        [InventoryAction.Wear] = "Vestir", [InventoryAction.Replace] = "Substituir o que está no lugar", [InventoryAction.Attach] = "Anexar", [InventoryAction.AttachHud] = "Anexar à HUD", [InventoryAction.Detach] = "Tirar",
        [InventoryAction.ApplyToObject] = "Aplicar no objeto escolhido", [InventoryAction.Play] = "Reproduzir", [InventoryAction.Copy] = "Copiar", [InventoryAction.Cut] = "Recortar",
        [InventoryAction.Paste] = "Colar", [InventoryAction.Duplicate] = "Duplicar", [InventoryAction.Rename] = "Renomear", [InventoryAction.MoveToFolder] = "Mover para pasta…",
        [InventoryAction.Favorite] = "Pôr nos favoritos", [InventoryAction.Unfavorite] = "Tirar dos favoritos", [InventoryAction.Delete] = "Excluir", [InventoryAction.Properties] = "Propriedades",
        [InventoryAction.NewSubfolder] = "Nova subpasta", [InventoryAction.Teleport] = "Teleportar", [InventoryAction.StopAnimations] = "Parar animações",
    };

    public static IReadOnlyList<InventoryChoice> For(InventoryFacts f)
    {
        var list = new List<InventoryChoice>();
        void Add(InventoryAction a, InventoryGroup g, bool enabled = true, string hint = "", string? label = null) => list.Add(new InventoryChoice(a, g, label ?? Labels[a], enabled, hint));
        if (f.InBin) return list; // the bin has its own buttons (restore, delete for good)
        if (f.IsFolder)
        {
            Add(InventoryAction.Open, InventoryGroup.Use); Add(InventoryAction.NewSubfolder, InventoryGroup.Organize);
            if (f.Clipboard) Add(InventoryAction.Paste, InventoryGroup.Organize, true, "Põe aqui o que foi copiado ou recortado.");
            const string system = "Pasta do sistema: não muda de nome nem de lugar e não pode ser excluída.";
            Add(InventoryAction.Cut, InventoryGroup.Organize, !f.SystemFolder, f.SystemFolder ? system : "Depois, «Colar» noutra pasta move esta pasta para lá.");
            Add(InventoryAction.Rename, InventoryGroup.Item, !f.SystemFolder, f.SystemFolder ? system : ""); Add(InventoryAction.MoveToFolder, InventoryGroup.Item, !f.SystemFolder, f.SystemFolder ? system : "");
            Add(InventoryAction.Delete, InventoryGroup.Item, !f.SystemFolder, f.SystemFolder ? system : "Vai para a lixeira, com o que tem dentro.");
            return list;
        }
        var copy = ItemRights.Has(f.OwnerRights, Right.Copy); var noCopy = "Este item não pode ser copiado.";
        var world = f.InWorld ? "" : "Entre numa ilha primeiro.";
        switch (f.Category)
        {
            case "packages":
                Add(InventoryAction.Place, InventoryGroup.Use, f.InWorld, f.InWorld ? (copy ? "Coloca à sua frente; o item fica no inventário." : "Coloca à sua frente; como não pode ser copiado, o item sai do inventário.") : world);
                Add(InventoryAction.Open, InventoryGroup.Use, true, "Ver as peças e do que é feita.");
                if (!f.Attached) Add(InventoryAction.AttachHud, InventoryGroup.Use, true, "Põe na sua tela, num dos oito pontos da HUD; só você vê. Os scripts dela continuam funcionando.");
                else Add(InventoryAction.Detach, InventoryGroup.Use, true, "Tira da tela ou do corpo.");
                break;
            case "objects": case "models": case "accessories": case "clothing":
                if (f.Attachable)
                {
                    if (f.Attached) Add(InventoryAction.Detach, InventoryGroup.Use, true, "Tira do corpo.");
                    else
                    {
                        if (f.Category is "clothing" or "accessories") { Add(InventoryAction.Wear, InventoryGroup.Use, true, "Veste no ponto do corpo, trocando o que estiver lá."); Add(InventoryAction.Attach, InventoryGroup.Use, true, "Veste junto do que já está no ponto."); }
                        else { Add(InventoryAction.Attach, InventoryGroup.Use, true, "Prende no corpo (mão direita; muda de ponto em Anexos do corpo)."); Add(InventoryAction.Replace, InventoryGroup.Use, true, "Prende no corpo no lugar do que estiver no ponto."); }
                        if (f.Category != "clothing") Add(InventoryAction.AttachHud, InventoryGroup.Use, true, "Põe na sua tela, num dos oito pontos da HUD; só você vê.");
                    }
                }
                if (f.Category != "clothing") Add(InventoryAction.Place, InventoryGroup.Use, f.InWorld, f.InWorld ? "Coloca à sua frente." : world);
                Add(InventoryAction.Preview, InventoryGroup.Use);
                if (f.Attached) Add(InventoryAction.Edit, InventoryGroup.Use, ItemRights.Has(f.OwnerRights, Right.Modify), ItemRights.Has(f.OwnerRights, Right.Modify) ? "Posição, giro e tamanho no corpo." : "Não pode ser modificado.");
                break;
            case "textures":
                Add(InventoryAction.Preview, InventoryGroup.Use, true, "Ver a imagem de perto.", "Visualizar");
                Add(InventoryAction.ApplyToObject, InventoryGroup.Use, f.ObjectSelected, f.ObjectSelected ? "Pinta o objeto escolhido no modo Construir." : "Escolha um objeto seu no modo Construir primeiro.");
                break;
            case "animations": Add(InventoryAction.Play, InventoryGroup.Use, true, "Toca a animação num esqueleto, sem sair no mundo."); Add(InventoryAction.StopAnimations, InventoryGroup.Use, true, "Para o gesto ou a animação do seu avatar."); break;
            case "gestures": Add(InventoryAction.Play, InventoryGroup.Use, f.InWorld, f.InWorld ? "Faz o gesto no seu avatar (animações e falas, em ordem)." : "Entre numa ilha primeiro."); Add(InventoryAction.StopAnimations, InventoryGroup.Use, true, "Para o gesto do seu avatar."); Add(InventoryAction.Edit, InventoryGroup.Use, ItemRights.Has(f.OwnerRights, Right.Modify), ItemRights.Has(f.OwnerRights, Right.Modify) ? "Define a palavra do chat (/oi) que faz o gesto." : "Sem o direito de modificar."); break;
            case "bodyparts":
                Add(InventoryAction.Wear, InventoryGroup.Use, true, "Aplica esta parte no seu avatar: uma forma salva pelo editor troca a forma inteira; uma pele troca a pele.");
                var modify = ItemRights.Has(f.OwnerRights, Right.Modify);
                Add(InventoryAction.Edit, InventoryGroup.Use, f.InWorld, !f.InWorld ? world : modify ? "Abre a forma ou a pele no editor de aparência, diante do espelho; Salvar grava aqui e no avatar." : "Este item não pode ser modificado: o editor abre, e «Salvar como» faz uma cópia sua.");
                break;
            case "landmarks": Add(InventoryAction.Teleport, InventoryGroup.Use, true, "Leva você ao lugar marcado."); break;
            case "sounds": Add(InventoryAction.Play, InventoryGroup.Use, true, "Toca o som só para você."); break;
            case "scripts": Add(InventoryAction.Edit, InventoryGroup.Use, true, "Abre o script no editor."); break;
            case "notecards": Add(InventoryAction.Open, InventoryGroup.Use, true, "Abre a nota."); break;
            default: Add(InventoryAction.Preview, InventoryGroup.Use); break;
        }
        Add(InventoryAction.Copy, InventoryGroup.Organize, copy, copy ? "Depois, «Colar» numa pasta põe uma cópia lá." : noCopy);
        Add(InventoryAction.Cut, InventoryGroup.Organize, true, "Depois, «Colar» numa pasta move o item para lá.");
        Add(InventoryAction.Duplicate, InventoryGroup.Organize, copy, copy ? "Uma cópia na mesma pasta." : noCopy);
        Add(InventoryAction.MoveToFolder, InventoryGroup.Organize);
        Add(InventoryAction.Rename, InventoryGroup.Item);
        Add(f.Favorite ? InventoryAction.Unfavorite : InventoryAction.Favorite, InventoryGroup.Item);
        Add(InventoryAction.Properties, InventoryGroup.Item, true, "Direitos (copiar, modificar, transferir) e histórico.");
        Add(InventoryAction.Delete, InventoryGroup.Item, !f.Attached, f.Attached ? "Tire do corpo antes." : "Vai para a lixeira (dá para restaurar).");
        return list;
    }
}
