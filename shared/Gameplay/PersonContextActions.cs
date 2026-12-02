namespace LifeVerse.Shared.Gameplay;

/// <summary>What the menu of the right button can offer for another person.</summary>
public enum PersonAction
{
    Profile, Message, AddFriend, AcceptFriend, CancelRequest, RemoveFriend, OfferTeleport, RequestTeleport, Follow, Unfollow, Mute, Unmute, Block, Unblock, InviteToGroup, Pay, Zoom, Report,
    GoToFriend, Favorite, Unfavorite, FriendSettings,
}

/// <summary>
/// The relation with the person as the platform tells it: "none", "friend", "pending_out" (a request sent), "pending_in" (a request received); whether the person blocked them or was
/// blocked by them, whether they are silenced, whether they are followed. <see cref="SameIsland"/>: the person stands on this island (teleport and following need it).
/// </summary>
public sealed record PersonFacts(string Friendship = "none", bool BlockedByMe = false, bool BlockedMe = false, bool Muted = false, bool Following = false, bool SameIsland = true, bool Known = true, bool InGroups = false, bool Favorite = false, bool CanGoTo = false);

public sealed record PersonChoice(PersonAction Action, string Label, bool Enabled, string Hint, int Order);

/// <summary>
/// The menu of the right button for another person, decided from the real relation: a friend can be removed, somebody else asked to be one; somebody blocked is offered
/// «Desbloquear» and nothing social; somebody silenced is offered «Remover silêncio»; somebody followed is offered «Parar de seguir». While the relation is still being read,
/// only what does not depend on it is offered.
/// </summary>
public static class PersonContextActions
{
    public const int QuickCount = 7;

    public static IReadOnlyList<PersonChoice> For(PersonFacts f)
    {
        var list = new List<PersonChoice>();
        void Add(PersonAction a, string label, int order, bool enabled = true, string hint = "") => list.Add(new PersonChoice(a, label, enabled, hint, order));
        Add(PersonAction.Profile, "Ver perfil", 0); Add(PersonAction.Zoom, "Dar zoom", 12);
        if (!f.Known) return list.OrderBy(c => c.Order).ToList();
        if (f.BlockedByMe)
        {
            Add(PersonAction.Unblock, "Desbloquear", 1, true, "Volta a poder conversar e ver esta pessoa.");
            Add(PersonAction.Report, "Denunciar", 14);
            return list.OrderBy(c => c.Order).ToList();
        }
        var blockedMe = f.BlockedMe; const string theyBlocked = "Esta pessoa não aceita contato seu.";
        Add(PersonAction.Message, "Enviar mensagem", 1, !blockedMe, blockedMe ? theyBlocked : "");
        switch (f.Friendship)
        {
            case "friend":
                Add(PersonAction.GoToFriend, "Ir até o amigo", 3, f.CanGoTo && !blockedMe, f.CanGoTo ? "Leva você até a ilha (e ao lugar, se a pessoa deixa) onde o amigo está." : "O amigo não está em uma ilha ou não deixa ninguém ir até ele.");
                Add(f.Favorite ? PersonAction.Unfavorite : PersonAction.Favorite, f.Favorite ? "Tirar dos favoritos" : "Pôr nos favoritos", 9, true, "Os favoritos ficam no alto da lista de amigos.");
                Add(PersonAction.FriendSettings, "Ajustes do amigo…", 9, true, "Lista, avisos e o que esta pessoa pode ver e fazer com você.");
                Add(PersonAction.RemoveFriend, "Remover amizade", 9); break;
            case "pending_out": Add(PersonAction.CancelRequest, "Cancelar pedido de amizade", 9); break;
            case "pending_in": Add(PersonAction.AcceptFriend, "Aceitar amizade", 2); break;
            default: Add(PersonAction.AddFriend, "Adicionar amigo", 2, !blockedMe, blockedMe ? theyBlocked : ""); break;
        }
        var here = f.SameIsland ? "" : "Vocês não estão na mesma ilha.";
        Add(PersonAction.OfferTeleport, "Oferecer teletransporte", 3, !blockedMe, blockedMe ? theyBlocked : "Convida a pessoa a vir até você.");
        Add(PersonAction.RequestTeleport, "Pedir para ir até", 4, !blockedMe, blockedMe ? theyBlocked : "Pede para ir até onde a pessoa está.");
        if (f.Following) Add(PersonAction.Unfollow, "Parar de seguir", 5);
        else Add(PersonAction.Follow, "Seguir", 5, !blockedMe && f.SameIsland, blockedMe ? theyBlocked : f.SameIsland ? "Seu avatar anda atrás desta pessoa enquanto estiverem na mesma ilha." : here);
        Add(PersonAction.Pay, "Pagar…", 6, !blockedMe, blockedMe ? theyBlocked : "Manda moedas pela carteira (você confirma o valor).");
        if (f.Friendship == "friend" && f.InGroups) Add(PersonAction.InviteToGroup, "Convidar para grupo…", 7);
        Add(f.Muted ? PersonAction.Unmute : PersonAction.Mute, f.Muted ? "Remover silêncio" : "Silenciar", 8, true, f.Muted ? "Volta a ouvir a voz e ver as mensagens do chat desta pessoa." : "Deixa de ouvir a voz e ver o chat desta pessoa, sem avisá-la.");
        Add(PersonAction.Block, "Bloquear", 10, true, "Corta conversas, amizade e convites com esta pessoa.");
        Add(PersonAction.Report, "Denunciar", 14);
        return list.OrderBy(c => c.Order).ToList();
    }

    public static IReadOnlyList<PersonChoice> Quick(IReadOnlyList<PersonChoice> all) => all.Where(c => c.Enabled).Take(QuickCount).ToList();
}
