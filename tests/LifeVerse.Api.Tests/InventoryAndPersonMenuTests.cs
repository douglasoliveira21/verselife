using LifeVerse.Shared.Gameplay;
using LifeVerse.Shared.Items;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The menus of the right button in the inventory (by kind of item) and on another person (by the real relation).</summary>
public sealed class InventoryAndPersonMenuTests
{
    private static IReadOnlyList<InventoryAction> Inv(InventoryFacts f) => InventoryContextActions.For(f).Select(c => c.Action).ToList();
    private static InventoryChoice InvChoice(InventoryFacts f, InventoryAction a) => InventoryContextActions.For(f).Single(c => c.Action == a);
    private static IReadOnlyList<PersonAction> Person(PersonFacts f) => PersonContextActions.For(f).Select(c => c.Action).ToList();

    [Fact]
    public void AConstructionIsPlacedOrOpenedAndNeverWorn()
    {
        var menu = Inv(new InventoryFacts("packages", ItemRights.Standard));
        Assert.Contains(InventoryAction.Place, menu); Assert.Contains(InventoryAction.Open, menu);
        Assert.DoesNotContain(InventoryAction.Wear, menu); Assert.DoesNotContain(InventoryAction.Attach, menu); Assert.DoesNotContain(InventoryAction.Play, menu);
        Assert.Contains("sai do inventário", InvChoice(new InventoryFacts("packages", ItemRights.Transfer), InventoryAction.Place).Hint);
        Assert.False(InvChoice(new InventoryFacts("packages", ItemRights.Standard, InWorld: false), InventoryAction.Place).Enabled);
    }

    [Fact]
    public void SomethingToWearIsWornReplacedOrTakenOff()
    {
        var clothes = Inv(new InventoryFacts("clothing", ItemRights.Standard, Attachable: true));
        Assert.Contains(InventoryAction.Wear, clothes); Assert.Contains(InventoryAction.Attach, clothes); Assert.DoesNotContain(InventoryAction.Detach, clothes); Assert.DoesNotContain(InventoryAction.Place, clothes);
        var worn = Inv(new InventoryFacts("clothing", ItemRights.Standard, Attachable: true, Attached: true));
        Assert.Contains(InventoryAction.Detach, worn); Assert.DoesNotContain(InventoryAction.Wear, worn); Assert.Contains(InventoryAction.Edit, worn);
        Assert.False(InvChoice(new InventoryFacts("clothing", ItemRights.Standard, Attachable: true, Attached: true), InventoryAction.Delete).Enabled);
        var model = Inv(new InventoryFacts("objects", ItemRights.Standard, Attachable: true));
        Assert.Contains(InventoryAction.Attach, model); Assert.Contains(InventoryAction.Replace, model); Assert.Contains(InventoryAction.Place, model);
        Assert.DoesNotContain(InventoryAction.Attach, Inv(new InventoryFacts("objects", ItemRights.Standard, Attachable: false))); // not a 3D model: nothing to wear
    }

    [Fact]
    public void EachKindShowsOnlyWhatItCanDo()
    {
        var texture = InventoryContextActions.For(new InventoryFacts("textures", ItemRights.Standard));
        Assert.Equal("Visualizar", texture.Single(c => c.Action == InventoryAction.Preview).Label); Assert.False(texture.Single(c => c.Action == InventoryAction.ApplyToObject).Enabled);
        Assert.True(InvChoice(new InventoryFacts("textures", ItemRights.Standard, ObjectSelected: true), InventoryAction.ApplyToObject).Enabled);
        Assert.Contains(InventoryAction.Play, Inv(new InventoryFacts("sounds", ItemRights.Standard))); Assert.Contains(InventoryAction.Play, Inv(new InventoryFacts("animations", ItemRights.Standard)));
        Assert.Contains(InventoryAction.Edit, Inv(new InventoryFacts("scripts", ItemRights.Standard))); Assert.DoesNotContain(InventoryAction.Place, Inv(new InventoryFacts("scripts", ItemRights.Standard)));
        Assert.Contains(InventoryAction.Open, Inv(new InventoryFacts("notecards", ItemRights.Standard)));
        foreach (var kind in new[] { "textures", "sounds", "animations", "scripts", "notecards" }) Assert.DoesNotContain(InventoryAction.Wear, Inv(new InventoryFacts(kind, ItemRights.Standard)));
    }

    [Fact]
    public void AnItemThatCannotBeCopiedGreysOutCopyAndDuplicateButCanStillBeCut()
    {
        var f = new InventoryFacts("textures", ItemRights.Modify | ItemRights.Transfer);
        Assert.False(InvChoice(f, InventoryAction.Copy).Enabled); Assert.False(InvChoice(f, InventoryAction.Duplicate).Enabled); Assert.True(InvChoice(f, InventoryAction.Cut).Enabled);
    }

    [Fact]
    public void AFolderOpensGetsSubfoldersAndPastesOnlyWhenSomethingWasCopied()
    {
        var plain = Inv(new InventoryFacts("", 0, IsFolder: true));
        Assert.Contains(InventoryAction.Open, plain); Assert.Contains(InventoryAction.NewSubfolder, plain); Assert.Contains(InventoryAction.Cut, plain); Assert.DoesNotContain(InventoryAction.Paste, plain);
        Assert.Contains(InventoryAction.Copy, plain); // since phase 4 of the full inventory a folder is copied whole (POST /folders/{id}/copy)
        Assert.Contains(InventoryAction.Paste, Inv(new InventoryFacts("", 0, IsFolder: true, Clipboard: true)));
        Assert.Empty(Inv(new InventoryFacts("textures", ItemRights.Standard, InBin: true)));
    }

    [Fact]
    public void SomebodyWhoIsNotAFriendCanBeAddedAndAFriendRemoved()
    {
        var stranger = Person(new PersonFacts());
        Assert.Contains(PersonAction.AddFriend, stranger); Assert.DoesNotContain(PersonAction.RemoveFriend, stranger); Assert.Contains(PersonAction.Block, stranger); Assert.Contains(PersonAction.Mute, stranger); Assert.Contains(PersonAction.Follow, stranger);
        var friend = Person(new PersonFacts("friend", InGroups: true));
        Assert.Contains(PersonAction.RemoveFriend, friend); Assert.DoesNotContain(PersonAction.AddFriend, friend); Assert.Contains(PersonAction.InviteToGroup, friend);
        Assert.Contains(PersonAction.CancelRequest, Person(new PersonFacts("pending_out"))); Assert.Contains(PersonAction.AcceptFriend, Person(new PersonFacts("pending_in")));
    }

    [Fact]
    public void BlockedSilencedAndFollowedPeopleShowTheWayBack()
    {
        var blocked = Person(new PersonFacts(BlockedByMe: true));
        Assert.Contains(PersonAction.Unblock, blocked); Assert.DoesNotContain(PersonAction.Block, blocked); Assert.DoesNotContain(PersonAction.Message, blocked); Assert.DoesNotContain(PersonAction.Follow, blocked);
        var muted = Person(new PersonFacts(Muted: true)); Assert.Contains(PersonAction.Unmute, muted); Assert.DoesNotContain(PersonAction.Mute, muted);
        var followed = Person(new PersonFacts(Following: true)); Assert.Contains(PersonAction.Unfollow, followed); Assert.DoesNotContain(PersonAction.Follow, followed);
        var theyBlocked = PersonContextActions.For(new PersonFacts(BlockedMe: true));
        Assert.False(theyBlocked.Single(c => c.Action == PersonAction.Message).Enabled); Assert.True(theyBlocked.Single(c => c.Action == PersonAction.Block).Enabled);
        Assert.False(PersonContextActions.For(new PersonFacts(SameIsland: false)).Single(c => c.Action == PersonAction.Follow).Enabled);
    }

    [Fact]
    public void WhileTheRelationIsUnknownOnlySafeActionsAppear()
    {
        var unknown = Person(new PersonFacts(Known: false));
        Assert.Contains(PersonAction.Profile, unknown); Assert.DoesNotContain(PersonAction.Block, unknown); Assert.DoesNotContain(PersonAction.AddFriend, unknown);
        Assert.True(PersonContextActions.Quick(PersonContextActions.For(new PersonFacts("friend"))).Count <= PersonContextActions.QuickCount);
    }
}
