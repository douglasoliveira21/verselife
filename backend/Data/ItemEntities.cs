namespace LifeVerse.Api.Data;

/// <summary>
/// One line of the history of who has held an item: when it was made, bought, given, sold on, copied. Always kept; shown to other people only when the
/// item allows it (<see cref="InventoryItem.ShowOwnerHistory"/>). Not tied to the item by a foreign key, so it survives the item being removed.
/// </summary>
public sealed class ItemOwnerRecord
{
    public Guid Id { get; set; }
    public Guid ItemId { get; set; }
    public Guid AssetId { get; set; }
    /// <summary>Who holds it from this moment.</summary>
    public Guid UserId { get; set; }
    /// <summary>Who held it before (empty when it was just made).</summary>
    public Guid? FromUserId { get; set; }
    /// <summary>created, purchase, transfer, gift, copy, resale, admin, legacy.</summary>
    public required string Reason { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>
/// The audit trail of everything done to the rights and the ownership of items, including what was refused. Only ever added to. Not tied to the item by
/// a foreign key, so the trail stays when an item or an account is gone.
/// </summary>
public sealed class ItemAuditEntry
{
    public Guid Id { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid ActorUserId { get; set; }
    /// <summary>rights_change, share_group, copy, transfer_offer, transfer_accept, transfer_reject, transfer_cancel, gift, purchase, resale, history_setting, admin, denied.</summary>
    public required string Action { get; set; }
    /// <summary>ok or denied.</summary>
    public required string Outcome { get; set; }
    public Guid? ItemId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? FromUserId { get; set; }
    public Guid? ToUserId { get; set; }
    /// <summary>Why it was refused, or the before and after of a change.</summary>
    public string Detail { get; set; } = string.Empty;
}

/// <summary>
/// A link of the inventory, as in the Second Life viewer: a name in a folder that points at an item the same person holds, without copying it. It is kept apart from the items on
/// purpose, so a link never counts as holding the thing (when the item is given away, the link only becomes broken). Deleting a link never touches the item.
/// </summary>
public sealed class InventoryLink
{
    public Guid Id { get; set; }
    public Guid OwnerUserId { get; set; }
    /// <summary>The folder the link is in (null: the top of the inventory).</summary>
    public Guid? FolderId { get; set; }
    /// <summary>The item it points at; when that item is gone, given away or in the bin, the link is broken.</summary>
    public Guid TargetItemId { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    /// <summary>Set when the link went to the bin with its folder (restoring the folder brings it back; removing the folder for good removes it).</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedWithFolderId { get; set; }
}

/// <summary>
/// An item offered by one person to another (a gift, or a transfer). The item stays with the giver, locked ("offered"), until the receiver answers; accepting
/// moves it in one step, so it never exists twice and never belongs to nobody. Offers that nobody answers expire and release the item.
/// </summary>
public sealed class ItemOffer
{
    public Guid Id { get; set; }
    public Guid ItemId { get; set; }
    public Guid AssetId { get; set; }
    public Guid FromUserId { get; set; }
    public Guid ToUserId { get; set; }
    /// <summary>gift or transfer.</summary>
    public required string Kind { get; set; }
    public string Message { get; set; } = string.Empty;
    /// <summary>The giver keeps their own item and the receiver gets a copy (only for items that can be copied). The giver's item is not locked.</summary>
    public bool KeepCopy { get; set; }
    /// <summary>pending, accepted, rejected, cancelled or expired.</summary>
    public required string Status { get; set; }
    /// <summary>Chosen by the sender: sending the same request twice gives the same offer, not two.</summary>
    public required string IdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    /// <summary>With KeepCopy, the receiver's new item.</summary>
    public Guid? ResultItemId { get; set; }
    /// <summary>Goes up with every answer; two answers at the same moment cannot both be applied.</summary>
    public long Revision { get; set; }
    /// <summary>Set on every offer of one folder given at once: the receiver can answer all of them together.</summary>
    public Guid? BatchId { get; set; }
    /// <summary>Where the item was inside the folder given, starting with that folder's name ("Kit/Roupas"): accepting rebuilds it under "Itens recebidos".</summary>
    public string? FolderPath { get; set; }
}

/// <summary>A folder of the public Library: shared by everybody, read only, filled by an administrator (as the Library of the Second Life viewer).</summary>
public sealed class LibraryFolder
{
    public Guid Id { get; set; }
    /// <summary>The folder it is in (null: the top of the Library).</summary>
    public Guid? ParentId { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>
/// A thing of the public Library: an asset of the administrator who put it there, with the name shown and the rights a copy gets. Nobody holds the entry itself: "Copiar para o meu
/// inventário" makes an ordinary item of that person pointing at the same asset (the file is never copied).
/// </summary>
public sealed class LibraryEntry
{
    public Guid Id { get; set; }
    public Guid? FolderId { get; set; }
    public Guid AssetId { get; set; }
    public required string Name { get; set; }
    /// <summary>What the person who copies it may do with the copy, and what the next owner may.</summary>
    public int OwnerRights { get; set; } = LifeVerse.Shared.Items.ItemRights.All;
    public int NextOwnerRights { get; set; } = LifeVerse.Shared.Items.ItemRights.All;
    public Guid AddedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
