using LifeVerse.Shared.Items;

namespace LifeVerse.Shared.Items;

/// <summary>What the menu of the right button can offer for an item (or a folder) of the inventory.</summary>
public enum InventoryAction
{
    Open, Preview, Place, Edit, Wear, Replace, Attach, Detach, ApplyToObject, Play,
    Copy, Cut, Paste, Duplicate, Rename, MoveToFolder, Favorite, Unfavorite, Delete, Properties,
    NewSubfolder, Teleport, StopAnimations, AttachHud,
    PasteLink, ShowOriginal, UseOriginal, WearOutfit, AddOutfit, UpdateOutfit, SaveOutfit,
    // phase 4 (the menus of the full inventory)
    ExpandAll, CollapseAll, SortByName, SortByDate, Give, AttachTo, ShowOnMap, WearAsTattoo, Export, Activate, Deactivate, ApplyMaterial, UseSetting, SaveSkyHere, PlayInWorld, PlayInWorldLoop,
}

/// <summary>The groups the full menu is divided in (each one under a heading, so no line has to shrink).</summary>
public enum InventoryGroup { Use, Organize, Item }

/// <summary>
/// What the person's client knows about an inventory entry when the right button is pressed on it. <see cref="Attachable"/>: the item is a 3D model the body can wear;
/// <see cref="Attached"/>: it is worn now; <see cref="Clipboard"/>: something was copied or cut and can be pasted here (only into a folder, or next to an item in its folder).
/// </summary>
public sealed record InventoryFacts(
    string Category, int OwnerRights, bool IsFolder = false, bool Attachable = false, bool Attached = false, bool Favorite = false, bool InWorld = true,
    bool ObjectSelected = false, bool Clipboard = false, bool InBin = false, bool SystemFolder = false,
    bool ClipboardItem = false, bool Outfit = false, bool OutfitsFolder = false, bool Link = false, bool Broken = false,
    bool Active = true, bool HasSubfolders = false, string Sort = "", int Picked = 1);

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
        [InventoryAction.PasteLink] = "Colar como link", [InventoryAction.ShowOriginal] = "Mostrar o original", [InventoryAction.UseOriginal] = "Usar o original",
        [InventoryAction.WearOutfit] = "Vestir", [InventoryAction.AddOutfit] = "Adicionar à roupa atual", [InventoryAction.UpdateOutfit] = "Atualizar com a roupa atual",
        [InventoryAction.SaveOutfit] = "Salvar a roupa atual como aparência…",
        [InventoryAction.ExpandAll] = "Expandir tudo", [InventoryAction.CollapseAll] = "Recolher tudo", [InventoryAction.SortByName] = "Ordenar por nome", [InventoryAction.SortByDate] = "Ordenar por data",
        [InventoryAction.Give] = "Dar a alguém…", [InventoryAction.AttachTo] = "Anexar em…", [InventoryAction.ShowOnMap] = "Mostrar no mapa", [InventoryAction.WearAsTattoo] = "Vestir como tatuagem…",
        [InventoryAction.Export] = "Exportar para o computador…", [InventoryAction.Activate] = "Ativar", [InventoryAction.Deactivate] = "Desativar",
        [InventoryAction.ApplyMaterial] = "Aplicar no objeto escolhido", [InventoryAction.UseSetting] = "Usar no meu céu", [InventoryAction.SaveSkyHere] = "Gravar o meu céu atual aqui",
        [InventoryAction.PlayInWorld] = "Tocar no mundo", [InventoryAction.PlayInWorldLoop] = "Tocar sem parar no mundo",
    };

    public static IReadOnlyList<InventoryChoice> For(InventoryFacts f)
    {
        var list = new List<InventoryChoice>();
        void Add(InventoryAction a, InventoryGroup g, bool enabled = true, string hint = "", string? label = null) => list.Add(new InventoryChoice(a, g, label ?? Labels[a], enabled, hint));
        if (f.InBin) return list; // the bin has its own buttons (restore, delete for good)
        if (f.Link) // a link: a pointer to an item of the person; it is never the item itself
        {
            const string broken = "Link quebrado: o original foi dado, vendido, usado ou está na lixeira.";
            Add(InventoryAction.UseOriginal, InventoryGroup.Use, !f.Broken, f.Broken ? broken : "Faz com o original o que um clique duplo faria (vestir, abrir, colocar…).");
            Add(InventoryAction.ShowOriginal, InventoryGroup.Use, !f.Broken, f.Broken ? broken : "Mostra o item original na árvore.");
            Add(InventoryAction.Cut, InventoryGroup.Organize, true, "Depois, «Colar» numa pasta move o link para lá.");
            Add(InventoryAction.MoveToFolder, InventoryGroup.Organize);
            Add(InventoryAction.Rename, InventoryGroup.Item, true, "Muda só o nome do link.");
            Add(InventoryAction.Delete, InventoryGroup.Item, true, "Apaga só o link; o item original continua.");
            return list;
        }
        if (f.IsFolder)
        {
            if (f.Outfit)
            {
                Add(InventoryAction.WearOutfit, InventoryGroup.Use, true, "Troca a roupa atual por esta aparência inteira.");
                Add(InventoryAction.AddOutfit, InventoryGroup.Use, true, "Põe as peças e objetos desta aparência por cima do que você veste.");
                Add(InventoryAction.UpdateOutfit, InventoryGroup.Organize, true, "A aparência passa a ser o que você veste agora.");
            }
            if (f.OutfitsFolder) Add(InventoryAction.SaveOutfit, InventoryGroup.Use, true, "Uma pasta nova aqui com links para o que você veste e o resto da aparência.");
            Add(InventoryAction.Open, InventoryGroup.Use);
            if (f.HasSubfolders) { Add(InventoryAction.ExpandAll, InventoryGroup.Use, true, "Abre esta pasta e todas as que estão dentro dela."); Add(InventoryAction.CollapseAll, InventoryGroup.Use, true, "Fecha esta pasta e todas as que estão dentro dela."); }
            if (!f.SystemFolder && !f.OutfitsFolder) Add(InventoryAction.Give, InventoryGroup.Item, true, "Oferece a pasta inteira a uma pessoa; os itens que não podem ser transferidos ficam com você.", "Dar a pasta a alguém…");
            Add(InventoryAction.NewSubfolder, InventoryGroup.Organize);
            Add(InventoryAction.Copy, InventoryGroup.Organize, true, "Depois, «Colar» noutra pasta põe lá uma cópia da pasta, com cópias dos itens que podem ser copiados.");
            if (f.Clipboard) Add(InventoryAction.Paste, InventoryGroup.Organize, true, "Põe aqui o que foi copiado ou recortado.");
            if (f.ClipboardItem) Add(InventoryAction.PasteLink, InventoryGroup.Organize, true, "Põe aqui um link para o item copiado ou recortado; o item fica onde está.");
            const string system = "Pasta do sistema: não muda de nome nem de lugar e não pode ser excluída.";
            Add(InventoryAction.Cut, InventoryGroup.Organize, !f.SystemFolder, f.SystemFolder ? system : "Depois, «Colar» noutra pasta move esta pasta para lá.");
            Add(InventoryAction.Rename, InventoryGroup.Item, !f.SystemFolder, f.SystemFolder ? system : ""); Add(InventoryAction.MoveToFolder, InventoryGroup.Item, !f.SystemFolder, f.SystemFolder ? system : "");
            Add(f.Sort == "name" ? InventoryAction.SortByDate : InventoryAction.SortByName, InventoryGroup.Organize, true, f.Sort == "name" ? "Os mais novos primeiro, em todas as pastas." : "Em ordem alfabética, em todas as pastas.");
            Add(InventoryAction.Properties, InventoryGroup.Item, true, "Onde fica, quando foi criada e o que tem dentro.");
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
                        Add(InventoryAction.AttachTo, InventoryGroup.Use, true, "Escolhe o ponto do corpo (cabeça, mão, costas…) onde prender.");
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
                Add(InventoryAction.WearAsTattoo, InventoryGroup.Use, true, "Cria uma tatuagem com esta imagem numa parte do corpo e a veste (a imagem precisa ser feita para o seu corpo).");
                Add(InventoryAction.Export, InventoryGroup.Use, copy, copy ? "Salva a imagem num arquivo do seu computador." : "Só imagens que podem ser copiadas saem do jogo.");
                break;
            case "animations":
                Add(InventoryAction.PlayInWorld, InventoryGroup.Use, f.InWorld, f.InWorld ? "O seu avatar faz a animação uma vez, e quem está perto vê." : "Entre numa ilha primeiro.");
                Add(InventoryAction.PlayInWorldLoop, InventoryGroup.Use, f.InWorld, f.InWorld ? "O seu avatar repete a animação até você andar ou parar; quem está perto (e quem chegar) vê." : "Entre numa ilha primeiro.");
                Add(InventoryAction.Play, InventoryGroup.Use, true, "Toca a animação num esqueleto, só para você ver.");
                Add(InventoryAction.StopAnimations, InventoryGroup.Use, true, "Para o gesto ou a animação do seu avatar."); break;
            case "gestures": Add(InventoryAction.Play, InventoryGroup.Use, f.InWorld, f.InWorld ? "Faz o gesto no seu avatar (animações e falas, em ordem)." : "Entre numa ilha primeiro."); Add(InventoryAction.StopAnimations, InventoryGroup.Use, true, "Para o gesto do seu avatar.");
                if (f.Active) Add(InventoryAction.Deactivate, InventoryGroup.Use, true, "A palavra do chat (/oi) deixa de fazer este gesto; ele continua no inventário.");
                else Add(InventoryAction.Activate, InventoryGroup.Use, true, "A palavra do chat (/oi) volta a fazer este gesto."); Add(InventoryAction.Edit, InventoryGroup.Use, ItemRights.Has(f.OwnerRights, Right.Modify), ItemRights.Has(f.OwnerRights, Right.Modify) ? "Define a palavra do chat (/oi) que faz o gesto." : "Sem o direito de modificar."); break;
            case "bodyparts":
                Add(InventoryAction.Wear, InventoryGroup.Use, true, "Aplica esta parte no seu avatar: uma forma salva pelo editor troca a forma inteira; uma pele troca a pele.");
                var modify = ItemRights.Has(f.OwnerRights, Right.Modify);
                Add(InventoryAction.Edit, InventoryGroup.Use, f.InWorld, !f.InWorld ? world : modify ? "Abre a forma ou a pele no editor de aparência, diante do espelho; Salvar grava aqui e no avatar." : "Este item não pode ser modificado: o editor abre, e «Salvar como» faz uma cópia sua.");
                break;
            case "tattoos": case "alphas": case "universals":   // a layer worn on the skin (phase 3): "Attached" is whether it is worn now
                if (f.Attached) Add(InventoryAction.Detach, InventoryGroup.Use, true, "Tira esta camada da pele.");
                else Add(InventoryAction.Wear, InventoryGroup.Use, true, f.Category == "alphas" ? "Esconde no seu avatar as partes do corpo que a máscara marca." : "Põe sobre a pele, por cima das camadas que já estão.");
                Add(InventoryAction.Edit, InventoryGroup.Use, ItemRights.Has(f.OwnerRights, Right.Modify), ItemRights.Has(f.OwnerRights, Right.Modify) ? "Escolhe a imagem, a cor e a transparência de cada parte do corpo." : "Não pode ser modificado.");
                break;
            case "landmarks": Add(InventoryAction.Teleport, InventoryGroup.Use, true, "Leva você ao lugar marcado."); Add(InventoryAction.ShowOnMap, InventoryGroup.Use, true, "Abre o mapa-múndi na ilha e no ponto do marco."); break;
            case "sounds": Add(InventoryAction.Play, InventoryGroup.Use, true, "Toca o som só para você."); break;
            case "scripts": Add(InventoryAction.Edit, InventoryGroup.Use, true, "Abre o script no editor."); break;
            case "notecards": Add(InventoryAction.Open, InventoryGroup.Use, true, "Abre a nota."); break;
            case "callingcards": Add(InventoryAction.Open, InventoryGroup.Use, true, "Abre o perfil da pessoa do cartão.", "Ver perfil"); break;
            case "photos": Add(InventoryAction.Preview, InventoryGroup.Use, true, "Ver a foto de perto.", "Visualizar"); Add(InventoryAction.Export, InventoryGroup.Use, copy, copy ? "Salva a foto num arquivo do seu computador." : "Só fotos que podem ser copiadas saem do jogo."); break;
            case "materials": Add(InventoryAction.ApplyMaterial, InventoryGroup.Use, f.ObjectSelected, f.ObjectSelected ? "Põe a cor, o brilho e a imagem deste material no objeto escolhido no modo Construir." : "Escolha um objeto seu no modo Construir primeiro."); break;
            case "settings":
                Add(InventoryAction.UseSetting, InventoryGroup.Use, f.InWorld, f.InWorld ? "A hora e o clima desta configuração, só para você (a ilha não muda)." : "Entre numa ilha primeiro.");
                Add(InventoryAction.SaveSkyHere, InventoryGroup.Use, f.InWorld && ItemRights.Has(f.OwnerRights, Right.Modify), !f.InWorld ? "Entre numa ilha primeiro." : ItemRights.Has(f.OwnerRights, Right.Modify) ? "Guarda nesta configuração a hora e o clima que você escolheu só para você." : "Não pode ser modificado.");
                break;
            default: Add(InventoryAction.Preview, InventoryGroup.Use); break;
        }
        if (ItemRights.Has(f.OwnerRights, Right.Transfer)) Add(InventoryAction.Give, InventoryGroup.Item, !f.Attached, f.Attached ? "Tire do corpo antes." : "Oferece o item a uma pessoa (ela aceita ou recusa).");
        var many = f.Picked > 1 ? " (os " + f.Picked + " escolhidos)" : "";
        Add(InventoryAction.Copy, InventoryGroup.Organize, copy, copy ? "Depois, «Colar» numa pasta põe uma cópia lá." : noCopy, f.Picked > 1 ? "Copiar" + many : null);
        Add(InventoryAction.Cut, InventoryGroup.Organize, true, "Depois, «Colar» numa pasta move o item para lá.", f.Picked > 1 ? "Recortar" + many : null);
        Add(InventoryAction.Duplicate, InventoryGroup.Organize, copy, copy ? "Uma cópia na mesma pasta." : noCopy);
        Add(InventoryAction.MoveToFolder, InventoryGroup.Organize);
        Add(InventoryAction.Rename, InventoryGroup.Item);
        Add(f.Favorite ? InventoryAction.Unfavorite : InventoryAction.Favorite, InventoryGroup.Item);
        Add(InventoryAction.Properties, InventoryGroup.Item, true, "Direitos (copiar, modificar, transferir) e histórico.");
        Add(InventoryAction.Delete, InventoryGroup.Item, !f.Attached, f.Attached ? "Tire do corpo antes." : "Vai para a lixeira (dá para restaurar).");
        return list;
    }
}
